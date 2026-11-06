using Dapper;
using Wsy.Job.Data;

namespace Wsy.Job.Workers;

/// <summary>
/// 设备在线状态巡检。
///
/// 采集接口收到数据时会把设备标成在线，但设备掉线不会主动通知，
/// 所以需要这个任务定期扫：超过阈值没数据就置为离线。
///
/// 两个参数都优先读库里的 SYS_Config，改配置不用重启服务：
///   Collect.OnlineThresholdSeconds  多久没数据算超时（默认 120 秒）
///   Collect.StatusCheckSeconds      巡检间隔（默认 60 秒）
/// 传感器 1 秒一报时，把巡检间隔调到 15 秒，掉线最快 20 秒内就能显示出来。
/// </summary>
public class DeviceStatusWorker : BackgroundService
{
    private readonly DbConnectionFactory _db;
    private readonly IConfiguration _config;
    private readonly ILogger<DeviceStatusWorker> _logger;

    public DeviceStatusWorker(DbConnectionFactory db, IConfiguration config, ILogger<DeviceStatusWorker> logger)
    {
        _db = db;
        _config = config;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // 启动后先等 10 秒，避免和数据库刚启动抢资源
        await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            int interval = await ReadCheckIntervalSecondsAsync();

            try
            {
                await RunOnceAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "设备在线状态巡检失败");
            }

            await Task.Delay(TimeSpan.FromSeconds(interval), stoppingToken);
        }
    }

    private async Task RunOnceAsync()
    {
        using var conn = _db.Create();

        int threshold = await ReadThresholdSecondsAsync(conn);

        int offlineCount = await conn.ExecuteAsync(
            @"UPDATE MON_Device
              SET OnlineStatus = 0
              WHERE Status = 1
                AND OnlineStatus = 1
                AND (LastDataTime IS NULL OR LastDataTime < DATEADD(SECOND, -@Seconds, GETDATE()))",
            new { Seconds = threshold });

        if (offlineCount > 0)
        {
            _logger.LogInformation("巡检：{Count} 台设备超时 {Seconds} 秒未上报，已标记离线", offlineCount, threshold);
        }
    }

    private async Task<int> ReadThresholdSecondsAsync(System.Data.IDbConnection conn)
    {
        try
        {
            string raw = await conn.ExecuteScalarAsync<string>(
                "SELECT ConfigValue FROM SYS_Config WHERE ConfigKey = 'Collect.OnlineThresholdSeconds'");

            if (int.TryParse(raw, out int value) && value > 0) return value;
        }
        catch
        {
            // 配置表读不到不影响巡检，走默认值
        }

        return _config.GetValue<int?>("Collect:OnlineThresholdSeconds") ?? 120;
    }

    /// <summary>巡检间隔：库里的 Collect.StatusCheckSeconds，限制在 5~600 秒，防止配错把库打爆。</summary>
    private async Task<int> ReadCheckIntervalSecondsAsync()
    {
        try
        {
            using var conn = _db.Create();

            string raw = await conn.ExecuteScalarAsync<string>(
                "SELECT ConfigValue FROM SYS_Config WHERE ConfigKey = 'Collect.StatusCheckSeconds'");

            if (int.TryParse(raw, out int value) && value > 0)
            {
                if (value < 5) return 5;
                if (value > 600) return 600;
                return value;
            }
        }
        catch
        {
            // 读不到就用默认值
        }

        return _config.GetValue<int?>("Collect:StatusCheckSeconds") ?? 60;
    }
}
