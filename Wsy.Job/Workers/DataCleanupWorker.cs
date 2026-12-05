using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using Wsy.Common.Helper;
using Wsy.Job.Data;
using Wsy.Job.Hosting;

namespace Wsy.Job.Workers;

/// <summary>
/// 历史数据清理。
///
/// 历史表是增长最快的表，不清理的话一年就上千万行，查询会越来越慢。
/// 两道闸门，先按行数、后按天数：
///   Collect.HistoryMaxRowsPerMetric  每设备每指标保留的最新行数（主手段，与上报频率无关）
///   Collect.HistoryKeepDays          超过这个天数的直接删（兜底，防陈旧数据积压）
/// 先按行数裁，再做天数删除，两道都分批（每批 5000 行），避免长时间锁表影响采集写入。
/// </summary>
public class DataCleanupWorker : LoopWorker
{
    private const int BatchSize = 5000;

    private readonly DbConnectionFactory _db;

    public DataCleanupWorker(DbConnectionFactory db) : base(db)
    {
        _db = db;
    }

    protected override string Name => "数据清理";

    /// <summary>启动后等 2 分钟，避开服务启动时的初始化高峰</summary>
    protected override TimeSpan InitialDelay => TimeSpan.FromMinutes(2);

    protected override async Task<TimeSpan> RunOnceAsync()
    {
        await CleanupAsync(Token);

        // 每 6 小时一轮，一天四次
        return TimeSpan.FromHours(6);
    }

    private async Task CleanupAsync(CancellationToken token)
    {
        using var conn = _db.Create();

        int realtimeKeepDays = await ReadConfigIntAsync(conn, "Collect.DataKeepDays",
            AppSettings.GetValue("Collect:DataKeepDays", 7));

        int historyKeepDays = await ReadConfigIntAsync(conn, "Collect.HistoryKeepDays",
            AppSettings.GetValue("Collect:HistoryKeepDays", 730));

        // 历史表行数上限（每设备每指标）。0 = 关闭按行数裁剪，只按天数删
        int maxRowsPerMetric = await ReadConfigIntAsync(conn, "Collect.HistoryMaxRowsPerMetric",
            AppSettings.GetValue("Collect:HistoryMaxRowsPerMetric", 1000000));

        int complianceKeepDays = await ReadConfigIntAsync(conn, "Collect.ComplianceKeepDays", 3650);

        // 实时表按入库时间清理（停用设备留下的陈旧行）
        int realtimeDeleted = await conn.ExecuteAsync(
            @"DELETE FROM MON_Data
              WHERE UpdateTime < DATE_ADD(NOW(), INTERVAL -@Days DAY)",
            new { Days = realtimeKeepDays });

        // 1) 先按行数裁剪：这是控制历史表体积的主手段，与上报频率无关，
        //    不管设备 1 秒报还是 60 秒报，单台设备的行数上限都是同一个值。
        int trimmedByRows = await TrimHistoryByRowCountAsync(conn, maxRowsPerMetric, token);

        // 2) 再按天数删作为兜底：设备少、上报慢时行数上限很久都到不了，
        //    这一层保证「三年前的陈旧数据」不会因为量小就一直留着。
        int historyDeleted = await DeleteInBatchesAsync(conn,
            @"DELETE FROM MON_DataHistory
              WHERE CollectTime < DATE_ADD(NOW(), INTERVAL -@Days DAY)
              LIMIT @Batch",
            new { Batch = BatchSize, Days = historyKeepDays }, token);

        // 达标率只删日记录：月/年是日记录派生出来的，ComplianceRateWorker 每轮会重算，
        // 日记录删掉后月/年自然收缩，不需要单独处理
        int complianceDeleted = await DeleteInBatchesAsync(conn,
            @"DELETE FROM MON_ComplianceRate
              WHERE PeriodType = 1
                AND PeriodKey < DATE_FORMAT(DATE_ADD(NOW(), INTERVAL -@Days DAY), '%Y-%m-%d')
              LIMIT @Batch",
            new { Batch = BatchSize, Days = complianceKeepDays }, token);

        // 登录日志留 90 天
        int logDeleted = await conn.ExecuteAsync(
            "DELETE FROM SYS_LoginLog WHERE LoginTime < DATE_ADD(NOW(), INTERVAL -90 DAY)");

        int total = realtimeDeleted + trimmedByRows + historyDeleted + complianceDeleted + logDeleted;

        if (total > 0)
        {
            LogHelper.Info(Name,
                "清理完成：实时 " + realtimeDeleted + " 行（>" + realtimeKeepDays + "天）、"
                + "明细按行数裁剪 " + trimmedByRows + " 行（上限 " + maxRowsPerMetric + " 行/指标）、"
                + "明细按天数删除 " + historyDeleted + " 行（>" + historyKeepDays + "天）、"
                + "达标率 " + complianceDeleted + " 行（>" + complianceKeepDays + "天）、"
                + "登录日志 " + logDeleted + " 行");
        }
    }

    /// <summary>
    /// 按行数上限裁剪历史表：每设备每指标保留最新的 N 行，多出来的从最旧的开始删。
    ///
    /// 为什么按设备指标维度而不是全表一把尺：全表上限会被「报得最勤的那台设备」吃掉配额，
    /// 设备多的现场会出现某些设备刚开始用就被挤掉历史的情况。
    ///
    /// 保留期的换算：N 行 / (86400 / 上报周期秒) = 保留天数。
    /// 例：100 万行、1 秒一报 ≈ 11.6 天；60 秒一报 ≈ 694 天。
    /// </summary>
    private async Task<int> TrimHistoryByRowCountAsync(
        System.Data.IDbConnection conn, int maxRowsPerMetric, CancellationToken token)
    {
        if (maxRowsPerMetric <= 0) return 0;

        var groups = (await conn.QueryAsync<HistoryGroup>(
            @"SELECT DeviceId, MonTypeId, COUNT(1) AS Cnt
              FROM MON_DataHistory
              GROUP BY DeviceId, MonTypeId
              HAVING COUNT(1) > @MaxRows",
            new { MaxRows = maxRowsPerMetric })).ToList();

        if (groups.Count == 0) return 0;

        int total = 0;

        foreach (var g in groups)
        {
            if (token.IsCancellationRequested) break;

            // 取「第 N+1 新」那一行的 Id，删掉 Id <= 它的行，正好把该指标压回 N 行。
            // 用 Id 而不是 CollectTime：Id 自增单调，等价于入库顺序，且走主键索引。
            long? cutoff = await conn.ExecuteScalarAsync<long?>(
                @"SELECT Id FROM (
                      SELECT Id FROM MON_DataHistory
                      WHERE DeviceId = @DeviceId AND MonTypeId = @MonTypeId
                      ORDER BY Id DESC
                      LIMIT 1 OFFSET @Offset
                  ) x",
                new { DeviceId = g.DeviceId, MonTypeId = g.MonTypeId, Offset = maxRowsPerMetric });

            if (!cutoff.HasValue) continue;

            total += await DeleteInBatchesAsync(conn,
                @"DELETE FROM MON_DataHistory
                  WHERE DeviceId = @DeviceId AND MonTypeId = @MonTypeId AND Id <= @CutId
                  LIMIT @Batch",
                new
                {
                    DeviceId = g.DeviceId,
                    MonTypeId = g.MonTypeId,
                    CutId = cutoff.Value,
                    Batch = BatchSize
                },
                token);
        }

        return total;
    }

    /// <summary>按设备指标统计行数时用的中间结果。</summary>
    private class HistoryGroup
    {
        public int DeviceId { get; set; }
        public int MonTypeId { get; set; }
        public long Cnt { get; set; }
    }

    /// <summary>
    /// 分批删除，每批 BatchSize 行，删满一批就歇 200 毫秒，避免长时间锁表影响采集写入。
    /// </summary>
    private static async Task<int> DeleteInBatchesAsync(
        System.Data.IDbConnection conn, string sql, object param, CancellationToken token)
    {
        int total = 0;

        while (!token.IsCancellationRequested)
        {
            int deleted = await conn.ExecuteAsync(sql, param);
            total += deleted;

            if (deleted < BatchSize) break;

            await Task.Delay(200, token);
        }

        return total;
    }

    private static async Task<int> ReadConfigIntAsync(System.Data.IDbConnection conn, string key, int fallback)
    {
        try
        {
            string raw = await conn.ExecuteScalarAsync<string>(
                "SELECT ConfigValue FROM SYS_Config WHERE ConfigKey = @Key", new { Key = key });

            if (int.TryParse(raw, out int value) && value > 0) return value;
        }
        catch
        {
            // 忽略，走默认值
        }

        return fallback;
    }
}
