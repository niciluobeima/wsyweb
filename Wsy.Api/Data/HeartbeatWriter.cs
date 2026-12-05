using System;

namespace Wsy.Api.Data;

/// <summary>
/// 采集接口的心跳。每收到上报就更新一次 SYS_JobHeartbeat 的「采集接口」行，
/// 后台首页据此判断"接口是不是真在收数据"（服务 Running 不代表业务正常）。
///
/// 节流 10 秒：传感器 1 秒一报时不能每条都写库，那样等于给每台设备加一次 UPDATE。
/// 10 秒的粒度对"判断是否还活着"完全够用。
///
/// 写失败一律吞掉：心跳是观测手段，不能因为心跳写不进去而影响采集。
/// 表结构见 DBScript/5.Data/021_JobHeartbeat_mysql.sql。
/// </summary>
public static class HeartbeatWriter
{
    /// <summary>任务名，与 Job 侧的任务名区分开</summary>
    public const string TaskName = "采集接口";

    /// <summary>
    /// 预期间隔（秒）。采集是持续上报，没有固定周期，
    /// 这里按"5 分钟没收到任何上报就算可疑"来设。
    /// </summary>
    public const int IntervalSeconds = 300;

    private static readonly object WriteLock = new object();
    private static DateTime _lastWrite = DateTime.MinValue;

    /// <summary>
    /// 打一次心跳。success=false 时把错误摘要记进 Message，后台能看到红字。
    /// </summary>
    public static void Touch(DbConnectionFactory db, bool success, string message = null)
    {
        if (db == null) return;

        // 节流：10 秒内只写一次
        lock (WriteLock)
        {
            if ((DateTime.Now - _lastWrite).TotalSeconds < 10) return;
            _lastWrite = DateTime.Now;
        }

        try
        {
            using var conn = db.Create();

            Dapper.SqlMapper.Execute(conn,
                @"INSERT INTO SYS_JobHeartbeat (TaskName, LastRunTime, IntervalSeconds, LastSuccess, Message)
                  VALUES (@Name, NOW(), @Interval, @Success, @Message)
                  ON DUPLICATE KEY UPDATE
                      LastRunTime     = VALUES(LastRunTime),
                      IntervalSeconds = VALUES(IntervalSeconds),
                      LastSuccess     = VALUES(LastSuccess),
                      Message         = VALUES(Message)",
                new
                {
                    Name = TaskName,
                    Interval = IntervalSeconds,
                    Success = success ? 1 : 0,
                    Message = Truncate(message, 300)
                });
        }
        catch
        {
            // 静默：心跳写不进去通常意味着库连不上，那采集本身也会报错并被记录，
            // 这里再刷一条只会把日志冲乱。观测手段失败不该影响主流程。
        }
    }

    private static string Truncate(string text, int max)
    {
        if (string.IsNullOrEmpty(text)) return null;
        return text.Length <= max ? text : text.Substring(0, max);
    }
}
