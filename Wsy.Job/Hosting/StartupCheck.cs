using System;
using System.Collections.Generic;
using System.Linq;
using Dapper;
using Wsy.Common.Helper;
using Wsy.Job.Data;

namespace Wsy.Job.Hosting
{
    /// <summary>
    /// 启动自检：检查程序依赖的数据表在不在。
    ///
    /// 为什么需要：2026-11-20 实测发现某台机器漏跑 `020` 脚本，
    /// `MON_ComplianceRate` 表不存在，结果「达标率统计」每轮抛异常、被自己 catch 吞掉，
    /// 服务状态一直是"正在运行"——功能废了很久没人发现。
    ///
    /// 这个检查把这类问题提前到启动那一刻：缺表直接写日志 + 写一条失败心跳，
    /// 后台首页立刻能看到「启动自检 异常 + 缺哪张表」。
    ///
    /// 注意：缺表不阻止服务启动。现场可能就想先跑起来看别的功能，
    /// 硬拦住反而让人没法操作；报清楚比拦住更有用。
    /// </summary>
    public static class StartupCheck
    {
        private const string LogModule = "启动自检";

        /// <summary>业务依赖的表。加新表时记得同步这里。</summary>
        private static readonly string[] RequiredTables =
        {
            // 系统
            "SYS_Config", "SYS_User", "SYS_AlertLevel", "SYS_LoginLog", "SYS_JobHeartbeat",
            // 监测
            "MON_Device", "MON_Type", "MON_Device_Type", "MON_Data", "MON_DataHistory",
            "MON_Alarm", "MON_DeviceStatusLog", "MON_ComplianceRate", "MON_DeviceCommand",
            // 推送
            "MON_Subscriber", "MON_PushLog"
        };

        /// <summary>
        /// 返回缺失的表名列表。连不上库时抛异常，由调用方处理。
        /// </summary>
        public static List<string> FindMissingTables(DbConnectionFactory db)
        {
            // MySQL 的 information_schema 里表名大小写跟建表时一致，
            // 而这里比对不区分大小写（Linux 上表名敏感，Windows 上不敏感，统一按小写比）。
            var existing = new HashSet<string>(
                new[] { "" },
                StringComparer.OrdinalIgnoreCase);

            using (var conn = db.Create())
            {
                var names = conn.Query<string>(
                    @"SELECT table_name
                      FROM information_schema.tables
                      WHERE table_schema = DATABASE()");

                existing = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
            }

            return RequiredTables.Where(t => !existing.Contains(t)).ToList();
        }

        /// <summary>
        /// 跑一次自检：正常就记一条日志；缺表就记 ERROR 并写失败心跳（后台会亮红灯）。
        /// 整个过程不抛异常 —— 自检本身失败不能影响服务启动。
        /// </summary>
        public static void Run(DbConnectionFactory db)
        {
            try
            {
                var missing = FindMissingTables(db);

                if (missing.Count == 0)
                {
                    LogHelper.Info(LogModule, "数据表检查通过（共 " + RequiredTables.Length + " 张）");

                    // 表都在，顺手查一下有没有演示数据没清 —— 部署到客户机器时最容易漏这个
                    CheckDemoData(db);
                    return;
                }

                string list = string.Join("、", missing);

                LogHelper.Error(LogModule,
                    "缺少 " + missing.Count + " 张表：" + list
                    + "。请按 DBScript/5.Data 的编号顺序执行对应脚本，否则相关功能会静默失效。");

                WriteHeartbeat(db, "缺少表：" + list);
            }
            catch (Exception ex)
            {
                // 连不上库是最常见的情况（MySQL 没起 / 连接串错），这条日志很有用
                LogHelper.Error(LogModule, "自检失败（可能是数据库连不上）：" + ex.Message, ex);
                try { WriteHeartbeat(db, "自检失败：" + ex.Message); } catch { }
            }
        }

        /// <summary>
        /// 检查是否还留着演示数据（Remark 以「示例数据」开头的账号）。
        ///
        /// 为什么要查：演示账号带着假 OpenId（oDemo...），留着的话
        /// 报警推送会一直对着假 openid 发、微信返回 40003，日志里全是失败，
        /// 而且现场看到"张三""李四"这种名字会以为是真的在用的账号。
        ///
        /// 只记 WARN，不写失败心跳 —— 演示数据不是故障，不该让后台亮红灯。
        /// </summary>
        private static void CheckDemoData(DbConnectionFactory db)
        {
            try
            {
                using (var conn = db.Create())
                {
                    int count = conn.ExecuteScalar<int>(
                        "SELECT COUNT(*) FROM SYS_User WHERE Remark LIKE '示例数据%'");

                    if (count > 0)
                    {
                        LogHelper.Warn(LogModule,
                            "检测到 " + count + " 条示例用户数据。正式交付前请执行 "
                            + "DBScript/5.Data/099_CleanDemoData_mysql.sql 清理干净。");
                    }
                }
            }
            catch (Exception ex)
            {
                LogHelper.Warn(LogModule, "示例数据检查失败（不影响启动）：" + ex.Message);
            }
        }

        /// <summary>
        /// 把自检结果写进心跳表，任务名固定「启动自检」。
        /// 正常时不写 —— 后台只在该出现的时候多出一行，不占常驻位置。
        /// </summary>
        private static void WriteHeartbeat(DbConnectionFactory db, string message)
        {
            using (var conn = db.Create())
            {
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
    }
}
