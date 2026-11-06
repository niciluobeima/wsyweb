using Dapper;
using Wsy.Job.Data;

namespace Wsy.Job.Workers;

/// <summary>
/// 过期数据清理。
///
/// 历史表是增长最快的表，不清理的话一年就上千万行，查询会越来越慢。
/// 分批删（每批 5000 行）而不是一条 DELETE 清全表，避免长时间锁表影响采集写入。
/// </summary>
public class DataCleanupWorker : BackgroundService
{
    private const int BatchSize = 5000;

    private readonly DbConnectionFactory _db;
    private readonly IConfiguration _config;
    private readonly ILogger<DataCleanupWorker> _logger;

    public DataCleanupWorker(DbConnectionFactory db, IConfiguration config, ILogger<DataCleanupWorker> logger)
    {
        _db = db;
        _config = config;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromMinutes(2), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "过期数据清理失败");
            }

            await Task.Delay(TimeSpan.FromHours(6), stoppingToken);
        }
    }

    private async Task RunOnceAsync(CancellationToken token)
    {
        using var conn = _db.Create();

        int realtimeKeepDays = await ReadConfigIntAsync(conn, "Collect.DataKeepDays",
            _config.GetValue<int?>("Collect:DataKeepDays") ?? 7);

        int historyKeepDays = await ReadConfigIntAsync(conn, "Collect.HistoryKeepDays",
            _config.GetValue<int?>("Collect:HistoryKeepDays") ?? 730);

        // 分层降采样阈值：近 N 天保留原始粒度，再往前降到 1 分钟，最后降到 5 分钟
        int keepRawDays = await ReadConfigIntAsync(conn, "Collect.KeepRawDays",
            _config.GetValue<int?>("Collect:KeepRawDays") ?? 30);

        int keepMinuteDays = await ReadConfigIntAsync(conn, "Collect.KeepMinuteDays",
            _config.GetValue<int?>("Collect:KeepMinuteDays") ?? 180);

        // 阈值必须递增，配错了就跳过降采样，免得把近期数据误删
        bool downsampleOk = keepRawDays > 0 && keepMinuteDays > keepRawDays && historyKeepDays > keepMinuteDays;

        int toMinuteDeleted = 0;
        int to5MinDeleted = 0;

        if (downsampleOk)
        {
            // 第 1 步：keepRawDays 之前、keepMinuteDays 之内的数据，每个「设备+指标+分钟」只留最早一条。
            // 注意：不能用「秒数=0」判断——采集时间是服务器收到的时刻，秒数没有规律（实测 24/16/44/19…），
            // 按秒数筛会把数据全删光。必须按时间分桶。
            toMinuteDeleted = await DeleteInBatchesAsync(conn,
                @"DELETE TOP (@Batch) FROM MON_DataHistory
                  WHERE Id IN (
                      SELECT Id FROM (
                          SELECT Id,
                                 ROW_NUMBER() OVER (
                                     PARTITION BY DeviceId, MonTypeId,
                                                  DATEADD(MINUTE, DATEDIFF(MINUTE, 0, CollectTime), 0)
                                     ORDER BY CollectTime
                                 ) AS rn
                          FROM MON_DataHistory
                          WHERE CollectTime < DATEADD(DAY, -@Raw, GETDATE())
                            AND CollectTime >= DATEADD(DAY, -@Minute, GETDATE())
                      ) t WHERE t.rn > 1
                  )",
                new { Batch = BatchSize, Raw = keepRawDays, Minute = keepMinuteDays }, token);

            // 第 2 步：keepMinuteDays 之前、保留期之内的数据，每个「设备+指标+5 分钟」只留最早一条
            to5MinDeleted = await DeleteInBatchesAsync(conn,
                @"DELETE TOP (@Batch) FROM MON_DataHistory
                  WHERE Id IN (
                      SELECT Id FROM (
                          SELECT Id,
                                 ROW_NUMBER() OVER (
                                     PARTITION BY DeviceId, MonTypeId,
                                                  DATEADD(MINUTE, (DATEDIFF(MINUTE, 0, CollectTime) / 5) * 5, 0)
                                     ORDER BY CollectTime
                                 ) AS rn
                          FROM MON_DataHistory
                          WHERE CollectTime < DATEADD(DAY, -@Minute, GETDATE())
                            AND CollectTime >= DATEADD(DAY, -@Days, GETDATE())
                      ) t WHERE t.rn > 1
                  )",
                new { Batch = BatchSize, Minute = keepMinuteDays, Days = historyKeepDays }, token);
        }
        else
        {
            _logger.LogWarning(
                "降采样阈值配置不合理（原始 {Raw} 天 / 分钟 {Minute} 天 / 保留 {Keep} 天），本轮跳过降采样",
                keepRawDays, keepMinuteDays, historyKeepDays);
        }

        // 实时表按入库时间清理（停用设备留下的陈旧行）
        int realtimeDeleted = await conn.ExecuteAsync(
            @"DELETE FROM MON_Data
              WHERE UpdateTime < DATEADD(DAY, -@Days, GETDATE())",
            new { Days = realtimeKeepDays });

        // 历史表删超期，分批
        int historyDeleted = await DeleteInBatchesAsync(conn,
            @"DELETE TOP (@Batch) FROM MON_DataHistory
              WHERE CollectTime < DATEADD(DAY, -@Days, GETDATE())",
            new { Batch = BatchSize, Days = historyKeepDays }, token);

        // 登录日志留 90 天
        int logDeleted = await conn.ExecuteAsync(
            "DELETE FROM SYS_LoginLog WHERE LoginTime < DATEADD(DAY, -90, GETDATE())");

        if (toMinuteDeleted + to5MinDeleted > 0)
        {
            _logger.LogInformation(
                "降采样完成：转 1 分钟粒度删除 {ToMinute} 行（>{Raw}天）、转 5 分钟粒度删除 {To5Min} 行（>{Minute}天）",
                toMinuteDeleted, keepRawDays, to5MinDeleted, keepMinuteDays);
        }

        if (realtimeDeleted + historyDeleted + logDeleted > 0)
        {
            _logger.LogInformation(
                "清理完成：实时 {Realtime} 行（>{RDay}天）、历史 {History} 行（>{HDay}天）、登录日志 {Log} 行",
                realtimeDeleted, realtimeKeepDays, historyDeleted, historyKeepDays, logDeleted);
        }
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
