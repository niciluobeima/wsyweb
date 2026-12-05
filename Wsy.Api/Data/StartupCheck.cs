using System;
using System.Collections.Generic;
using System.Linq;
using Dapper;
using Microsoft.Extensions.Logging;

namespace Wsy.Api.Data;

/// <summary>
/// 启动自检：检查程序依赖的数据表在不在。
///
/// 和 Wsy.Job 里的同名类是一套逻辑（两个项目独立部署，各带一份）。
/// 目的：把「漏跑脚本」这类问题提前到启动那一刻暴露，
/// 而不是等某条上报进来、跑到某张表才炸。
///
/// 缺表不阻止启动 —— 现场要能先进后台改配置，硬拦住反而没法操作。
/// 但会在日志里写 ERROR，并写一条失败心跳，后台首页「系统状态」会亮红灯。
/// </summary>
public static class StartupCheck
{
    /// <summary>接口服务依赖的表。加新表时同步这里。</summary>
    private static readonly string[] RequiredTables =
    {
        "SYS_Config", "SYS_User", "SYS_AlertLevel", "SYS_JobHeartbeat",
        "MON_Device", "MON_Type", "MON_Device_Type", "MON_Data", "MON_DataHistory",
        "MON_Alarm", "MON_DeviceCommand", "MON_Subscriber", "MON_PushLog"
    };

    public static List<string> FindMissingTables(DbConnectionFactory db)
    {
        using var conn = db.Create();

        var names = conn.Query<string>(
            @"SELECT table_name
              FROM information_schema.tables
              WHERE table_schema = DATABASE()");

        // Windows 下表名不敏感、Linux 敏感，统一按不区分大小写比对
        var existing = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);

        return RequiredTables.Where(t => !existing.Contains(t)).ToList();
    }

    /// <summary>
    /// 跑一次自检。整个过程不抛异常：自检失败不能影响服务启动。
    /// </summary>
    public static void Run(DbConnectionFactory db, ILogger logger)
    {
        try
        {
            var missing = FindMissingTables(db);

            if (missing.Count == 0)
            {
                logger.LogInformation("启动自检：数据表检查通过（共 {Count} 张）", RequiredTables.Length);
                return;
            }

            string list = string.Join("、", missing);

            logger.LogError("启动自检：缺少 {Count} 张表：{Tables}。请按 DBScript/5.Data 的编号顺序执行对应脚本，否则相关功能会静默失效。",
                missing.Count, list);

            WriteHeartbeat(db, "缺少表：" + list);
        }
        catch (Exception ex)
        {
            // 数据库连不上是最常见的原因（MySQL 没起 / 连接串错）
            logger.LogError(ex, "启动自检失败（可能是数据库连不上）");

            try { WriteHeartbeat(db, "自检失败：" + ex.Message); } catch { }
        }
    }

    /// <summary>把自检结果写进心跳表，任务名固定「启动自检」。正常时不写。</summary>
    private static void WriteHeartbeat(DbConnectionFactory db, string message)
    {
        using var conn = db.Create();

        conn.Execute(
            @"INSERT INTO SYS_JobHeartbeat (TaskName, LastRunTime, IntervalSeconds, LastSuccess, Message)
              VALUES ('启动自检', NOW(), 86400, 0, @Message)
              ON DUPLICATE KEY UPDATE
                  LastRunTime     = NOW(),
                  IntervalSeconds = 86400,
                  LastSuccess     = 0,
                  Message         = VALUES(Message)",
            new { Message = message.Length > 300 ? message.Substring(0, 300) : message });
    }
}
