using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using Wsy.Common.Helper;
using Wsy.Job.Data;
using Wsy.Job.Hosting;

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
public class DeviceStatusWorker : LoopWorker
{
    private readonly DbConnectionFactory _db;

    public DeviceStatusWorker(DbConnectionFactory db) : base(db)
    {
        _db = db;
    }

    protected override string Name => "在线巡检";

    protected override TimeSpan InitialDelay => TimeSpan.FromSeconds(10);

    protected override async Task<TimeSpan> RunOnceAsync()
    {
        int interval = await ReadCheckIntervalSecondsAsync();

        await MarkOfflineAsync();

        return TimeSpan.FromSeconds(interval);
    }

    private async Task MarkOfflineAsync()
    {
        using var conn = _db.Create();

        int threshold = await ReadThresholdSecondsAsync(conn);

        // 先查出「这一轮要判离线」的设备，UPDATE 之后再按这批 Id 写状态变更日志。
        // 不能只拿 UPDATE 的影响行数——那样不知道具体是哪几台，日志就写不出来。
        var toOffline = (await conn.QueryAsync<int>(
            @"SELECT Id FROM MON_Device
              WHERE Status = 1
                AND OnlineStatus = 1
                AND (LastDataTime IS NULL OR LastDataTime < DATE_ADD(NOW(), INTERVAL -@Seconds SECOND))",
            new { Seconds = threshold })).ToList();

        if (toOffline.Count == 0) return;

        await conn.ExecuteAsync(
            "UPDATE MON_Device SET OnlineStatus = 0 WHERE Id IN @Ids",
            new { Ids = toOffline });

        // 在线记录：每台掉线设备写一条，供「在线记录」页面统计掉线次数与离线时长
        await conn.ExecuteAsync(
            @"INSERT INTO MON_DeviceStatusLog (DeviceId, Status, ChangeTime)
              VALUES (@DeviceId, 0, NOW())",
            toOffline.Select(id => new { DeviceId = id }));

        LogHelper.Info(Name, "巡检：" + toOffline.Count + " 台设备超时 " + threshold + " 秒未上报，已标记离线");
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

        return AppSettings.GetValue("Collect:OnlineThresholdSeconds", 120);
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

        return AppSettings.GetValue("Collect:StatusCheckSeconds", 60);
    }
}
