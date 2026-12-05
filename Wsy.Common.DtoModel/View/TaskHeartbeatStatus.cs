using System;
using System.Collections.Generic;

namespace Wsy.Common.DtoModel
{
    /// <summary>
    /// 任务心跳的展示状态（后台首页「系统状态」卡片直接用这个）。
    ///
    /// 为什么不在视图里算：判定规则（几倍间隔算黄/算红）属于业务规则，
    /// 放控制器里算好，视图只负责渲染颜色。
    /// </summary>
    public class TaskHeartbeatStatus
    {
        public string TaskName { get; set; }

        /// <summary>0 = 正常（绿）、1 = 延迟（黄）、2 = 异常（红）、3 = 未运行（灰）</summary>
        public int Level { get; set; }

        /// <summary>状态文字：正常 / 延迟 / 异常 / 未运行</summary>
        public string StatusText { get; set; }

        /// <summary>最后执行时间，未运行时为 null</summary>
        public DateTime? LastRunTime { get; set; }

        /// <summary>人性化时间："12 秒前" / "3 分钟前" / "从未运行"</summary>
        public string LastRunText { get; set; }

        /// <summary>失败原因（正常时为空）</summary>
        public string Message { get; set; }

        /// <summary>
        /// 按「距上次执行多久」判定状态。
        ///
        /// 规则：超过 2 倍预期间隔算延迟，超过 5 倍算异常；
        /// 最近一次执行失败直接判异常（哪怕刚跑过）。
        /// </summary>
        public static TaskHeartbeatStatus From(TaskHeartbeatView beat, string taskName, DateTime now)
        {
            if (beat == null)
            {
                return new TaskHeartbeatStatus
                {
                    TaskName = taskName,
                    Level = 3,
                    StatusText = "未运行",
                    LastRunText = "从未运行"
                };
            }

            double ageSeconds = (now - beat.LastRunTime).TotalSeconds;
            int interval = beat.IntervalSeconds > 0 ? beat.IntervalSeconds : 60;

            int level;
            string text;

            if (beat.LastSuccess == 0)
            {
                level = 2;
                text = "异常";
            }
            else if (ageSeconds > interval * 5)
            {
                level = 2;
                text = "异常";
            }
            else if (ageSeconds > interval * 2)
            {
                level = 1;
                text = "延迟";
            }
            else
            {
                level = 0;
                text = "正常";
            }

            return new TaskHeartbeatStatus
            {
                TaskName = taskName,
                Level = level,
                StatusText = text,
                LastRunTime = beat.LastRunTime,
                LastRunText = Humanize(ageSeconds),
                Message = level == 0 ? "" : (beat.Message ?? "")
            };
        }

        private static string Humanize(double seconds)
        {
            if (seconds < 0) seconds = 0;
            if (seconds < 60) return (int)seconds + " 秒前";
            if (seconds < 3600) return (int)(seconds / 60) + " 分钟前";
            if (seconds < 86400) return (int)(seconds / 3600) + " 小时前";
            return (int)(seconds / 86400) + " 天前";
        }

        /// <summary>
        /// 把心跳表数据补齐成固定 5 项（表里没有的显示「未运行」）。
        /// 这样首页永远是同样的 5 行，少了谁一眼能看出来。
        /// </summary>
        public static List<TaskHeartbeatStatus> BuildAll(List<TaskHeartbeatView> beats)
        {
            // 顺序按「出问题的可能性」排：采集接口在最前，它停了等于系统废了
            string[] tasks = { "采集接口", "在线巡检", "报警推送", "达标率统计", "数据清理" };

            var now = DateTime.Now;
            var result = new List<TaskHeartbeatStatus>();

            // 启动自检只在出问题时才占一行（缺表 / 连不上库），正常时后台看不到它，
            // 免得跟 5 个常驻任务混在一起。
            TaskHeartbeatView selfCheck = null;
            if (beats != null)
            {
                foreach (var b in beats)
                {
                    if (b.TaskName == "启动自检") { selfCheck = b; break; }
                }
            }

            if (selfCheck != null && selfCheck.LastSuccess == 0)
            {
                result.Add(From(selfCheck, "启动自检", now));
            }

            foreach (var name in tasks)
            {
                TaskHeartbeatView beat = null;
                if (beats != null)
                {
                    foreach (var b in beats)
                    {
                        if (b.TaskName == name) { beat = b; break; }
                    }
                }

                result.Add(From(beat, name, now));
            }

            return result;
        }
    }
}
