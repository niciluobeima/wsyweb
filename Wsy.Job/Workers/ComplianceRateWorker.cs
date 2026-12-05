using System;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using Wsy.Common.Helper;
using Wsy.Job.Data;
using Wsy.Job.Hosting;

namespace Wsy.Job.Workers;

/// <summary>
/// 达标率统计：日 / 月 / 年。
///
/// 口径：某设备某指标在一个周期内，参与统计的采样条数 TotalCount，
/// 其中落在阈值区间内的 OkCount。达标率 = OkCount / TotalCount。
///
/// 阈值来源与报警判定保持一致（见 Wsy.Api/CollectService）：
///   优先取 MON_Device_Type 的单设备双限，没配则退回 MON_Type 的默认上下限。
///   两侧都为空的指标不参与统计——没有阈值就没有「达标」可言，硬算出来的 100% 是假数据。
///
/// 与 PZProject 的差别：
///   1. PZ 分三张表（日/月/年各一张），这里单表 + PeriodType，加一种周期不用改表结构；
///   2. PZ 只判上限（Value < UpperLimit），低于下限的读数会被算成达标；
///      这里用双限，MinValue <= Value <= MaxValue；
///   3. PZ 的设备白名单硬编码在代码里（1~10、60~63），新增设备要改代码重编译。
///      这里按指标阈值是否存在动态判定，没有任何白名单。
///
/// 已知取舍：阈值事后修改不会回溯重算历史达标率。要重算只能把对应周期的
/// MON_ComplianceRate 行删掉，让任务按回溯窗口重跑（PeriodType=1 的行删掉即可，
/// 月/年由日记录重新汇总）。
/// </summary>
public class ComplianceRateWorker : LoopWorker
{
    /// <summary>日记录的增量重叠天数：补传数据会让已统计的日发生偏移。</summary>
    private const int DailyOverlapDays = 2;

    /// <summary>单轮最多处理多少个待统计日，避免首次上线时一口气扫整年明细。</summary>
    private const int MaxDaysPerRound = 7;

    private readonly DbConnectionFactory _db;

    public ComplianceRateWorker(DbConnectionFactory db) : base(db)
    {
        _db = db;
    }

    protected override string Name => "达标率统计";

    /// <summary>启动等 90 秒：让聚合任务先把小时/天桶铺好，避免两个任务同时扫明细</summary>
    protected override TimeSpan InitialDelay => TimeSpan.FromSeconds(90);

    protected override async Task<TimeSpan> RunOnceAsync()
    {
        int interval = 30;
        bool enabled = true;

        try
        {
            using var conn = _db.Create();

            enabled = await IsEnabledAsync(conn);

            if (enabled)
            {
                interval = await ReadConfigIntAsync(conn, "Collect.ComplianceIntervalMinutes", 30);
                if (interval < 5) interval = 5;
                if (interval > 1440) interval = 1440;

                int lookbackDays = await ReadConfigIntAsync(conn, "Collect.ComplianceLookbackDays", 30);
                if (lookbackDays < 1) lookbackDays = 1;
                if (lookbackDays > 730) lookbackDays = 730;

                int days = await AggregateDailyAsync(conn, lookbackDays);
                await RollUpMonthlyYearlyAsync(conn, Token);

                if (days > 0)
                {
                    LogHelper.Info(Name, "达标率统计完成：本轮处理 " + days + " 天，并按日结果重算了月/年汇总");
                }
            }
        }
        catch (Exception ex)
        {
            // 这里自己吞异常而不抛给基类：统计失败要按正常间隔重试，
            // 而不是基类默认的「1 分钟后重试」——那样会在库有压力时反复重扫。
            // 但必须显式标记失败，否则心跳会显示"成功"，后台看不到问题。
            LogHelper.Error(Name, "达标率统计失败，等待下一轮重试", ex);
            MarkRunFailure(ex.Message);
        }

        // 关闭时不空转，5 分钟看一次开关
        return enabled ? TimeSpan.FromMinutes(interval) : TimeSpan.FromMinutes(5);
    }

    /// <summary>
    /// 统计已闭合日的达标率，返回本轮处理的日数。
    /// 逐日一条 SQL：能走 IX_MON_DataHistory_Time 的时间范围索引，也不会把一天以上的明细拉进内存。
    /// </summary>
    private async Task<int> AggregateDailyAsync(System.Data.IDbConnection conn, int lookbackDays)
    {
        var today = DateTime.Today;
        if (today <= DateTime.MinValue.AddDays(1)) return 0;

        // 水位：已有日记录的最大日期；没有则从回溯窗口起点开始
        string maxKey = await conn.ExecuteScalarAsync<string>(
            "SELECT MAX(PeriodKey) FROM MON_ComplianceRate WHERE PeriodType = 1");

        DateTime begin;

        if (!string.IsNullOrEmpty(maxKey) && DateTime.TryParse(maxKey, out var lastDay))
        {
            begin = lastDay.Date.AddDays(-DailyOverlapDays);
        }
        else
        {
            begin = today.AddDays(-lookbackDays);
        }

        var floor = today.AddDays(-lookbackDays);
        if (begin < floor) begin = floor;

        int processed = 0;

        // 一天一条语句，最多 MaxDaysPerRound 天，剩下的下一轮继续（首轮上线不会长时间占库）
        for (var day = begin; day < today && processed < MaxDaysPerRound; day = day.AddDays(1))
        {
            // 只统计「已闭合」的日：当天数据还在进来，算出来的达标率会随时间往下掉
            var param = new { Begin = day, End = day.AddDays(1) };

            int inserted = await conn.ExecuteAsync(
                @"INSERT IGNORE INTO MON_ComplianceRate
                      (DeviceId, MonTypeId, PeriodType, PeriodKey, TotalCount, OkCount, UpdateTime)
                  SELECT h.DeviceId,
                         h.MonTypeId,
                         1,
                         DATE_FORMAT(@Begin, '%Y-%m-%d'),
                         COUNT(1),
                         SUM(CASE
                                 WHEN (COALESCE(dt.MinValue, t.DefaultMin) IS NULL
                                       OR h.Value >= COALESCE(dt.MinValue, t.DefaultMin))
                                  AND (COALESCE(dt.MaxValue, t.DefaultMax) IS NULL
                                       OR h.Value <= COALESCE(dt.MaxValue, t.DefaultMax))
                                 THEN 1 ELSE 0
                             END),
                         NOW()
                  FROM MON_DataHistory h
                  INNER JOIN MON_Type t ON t.Id = h.MonTypeId
                  LEFT JOIN MON_Device_Type dt ON dt.DeviceId = h.DeviceId AND dt.MonTypeId = h.MonTypeId
                  WHERE h.CollectTime >= @Begin AND h.CollectTime < @End
                    AND (COALESCE(dt.MinValue, t.DefaultMin) IS NOT NULL
                         OR COALESCE(dt.MaxValue, t.DefaultMax) IS NOT NULL)
                  GROUP BY h.DeviceId, h.MonTypeId",
                param);

            // 已统计过的日重算（补传数据、阈值微调后都能在这一步被纠正）
            int updated = await conn.ExecuteAsync(
                @"UPDATE MON_ComplianceRate r
                  INNER JOIN (
                      SELECT h.DeviceId,
                             h.MonTypeId,
                             COUNT(1) AS TotalCount,
                             SUM(CASE
                                     WHEN (COALESCE(dt.MinValue, t.DefaultMin) IS NULL
                                           OR h.Value >= COALESCE(dt.MinValue, t.DefaultMin))
                                      AND (COALESCE(dt.MaxValue, t.DefaultMax) IS NULL
                                           OR h.Value <= COALESCE(dt.MaxValue, t.DefaultMax))
                                     THEN 1 ELSE 0
                                 END) AS OkCount
                      FROM MON_DataHistory h
                      INNER JOIN MON_Type t ON t.Id = h.MonTypeId
                      LEFT JOIN MON_Device_Type dt ON dt.DeviceId = h.DeviceId AND dt.MonTypeId = h.MonTypeId
                      WHERE h.CollectTime >= @Begin AND h.CollectTime < @End
                        AND (COALESCE(dt.MinValue, t.DefaultMin) IS NOT NULL
                             OR COALESCE(dt.MaxValue, t.DefaultMax) IS NOT NULL)
                      GROUP BY h.DeviceId, h.MonTypeId
                  ) s ON r.DeviceId = s.DeviceId
                     AND r.MonTypeId = s.MonTypeId
                  SET r.TotalCount = s.TotalCount,
                      r.OkCount = s.OkCount,
                      r.UpdateTime = NOW()
                  WHERE r.PeriodType = 1
                    AND r.PeriodKey = DATE_FORMAT(@Begin, '%Y-%m-%d')",
                param);

            if (inserted > 0 || updated > 0) processed++;
        }

        return processed;
    }

    /// <summary>
    /// 月 / 年由日记录累加，不重复扫明细。
    /// 这一段是全量重算（表很小，设备数×指标数×周期数），换来「结果永远等于日记录之和」，
    /// 不会因为某天漏统计而长期偏差。
    /// </summary>
    private async Task RollUpMonthlyYearlyAsync(System.Data.IDbConnection conn, CancellationToken token)
    {
        if (token.IsCancellationRequested) return;

        using var tran = conn.BeginTransaction();

        try
        {
            await conn.ExecuteAsync(
                "DELETE FROM MON_ComplianceRate WHERE PeriodType IN (2, 3)", null, tran);

            // 月：2026-11
            await conn.ExecuteAsync(
                @"INSERT INTO MON_ComplianceRate
                      (DeviceId, MonTypeId, PeriodType, PeriodKey, TotalCount, OkCount, UpdateTime)
                  SELECT DeviceId,
                         MonTypeId,
                         2,
                         LEFT(PeriodKey, 7),
                         SUM(TotalCount),
                         SUM(OkCount),
                         NOW()
                  FROM MON_ComplianceRate
                  WHERE PeriodType = 1
                  GROUP BY DeviceId, MonTypeId, LEFT(PeriodKey, 7)",
                null, tran);

            // 年：2026
            await conn.ExecuteAsync(
                @"INSERT INTO MON_ComplianceRate
                      (DeviceId, MonTypeId, PeriodType, PeriodKey, TotalCount, OkCount, UpdateTime)
                  SELECT DeviceId,
                         MonTypeId,
                         3,
                         LEFT(PeriodKey, 4),
                         SUM(TotalCount),
                         SUM(OkCount),
                         NOW()
                  FROM MON_ComplianceRate
                  WHERE PeriodType = 1
                  GROUP BY DeviceId, MonTypeId, LEFT(PeriodKey, 4)",
                null, tran);

            tran.Commit();
        }
        catch
        {
            try { tran.Rollback(); } catch { /* 事务可能已回滚 */ }
            throw;
        }
    }

    private static async Task<bool> IsEnabledAsync(System.Data.IDbConnection conn)
    {
        try
        {
            string raw = await conn.ExecuteScalarAsync<string>(
                "SELECT ConfigValue FROM SYS_Config WHERE ConfigKey = 'Collect.ComplianceEnabled'");

            if (string.IsNullOrWhiteSpace(raw)) return true;    // 没有这项按开启处理
            return raw.Trim() != "0";
        }
        catch
        {
            return true;
        }
    }

    private static async Task<int> ReadConfigIntAsync(System.Data.IDbConnection conn, string key, int fallback)
    {
        try
        {
            string raw = await conn.ExecuteScalarAsync<string>(
                "SELECT ConfigValue FROM SYS_Config WHERE ConfigKey = @Key", new { Key = key });

            if (int.TryParse(raw, out int value) && value >= 0) return value;
        }
        catch
        {
            // 走默认值
        }

        return fallback;
    }
}
