using System;

namespace Wsy.Common.DtoModel
{
    /// <summary>
    /// 任务心跳（SYS_JobHeartbeat 的一行）。
    ///
    /// 用途：后台首页「系统状态」卡片据此判断每个任务是不是还活着。
    /// 服务状态是 Running 只能证明进程在，这张表能证明「业务真的在跑」。
    /// </summary>
    public class TaskHeartbeatView
    {
        /// <summary>任务名：在线巡检 / 数据清理 / 达标率统计 / 报警推送 / 采集接口</summary>
        public string TaskName { get; set; }

        /// <summary>最后一次执行时间</summary>
        public DateTime LastRunTime { get; set; }

        /// <summary>预期间隔（秒）。判断超时用：超过 2 倍变黄、5 倍变红</summary>
        public int IntervalSeconds { get; set; }

        /// <summary>
        /// 最近一次是否成功。数据库是 tinyint(1)，
        /// 不用 bool 是怕 EF 的 SqlQuery 在映射时对 tinyint 处理不一致。
        /// </summary>
        public int LastSuccess { get; set; }

        /// <summary>失败时的错误摘要</summary>
        public string Message { get; set; }
    }
}
