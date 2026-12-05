-- ============================================================
-- 021 任务心跳表
--
-- 解决什么问题：Windows 服务状态是 Running，不代表业务真的在跑。
-- 典型"假活"：
--   · 数据库密码被改 → 采集写入全失败，服务还是 Running
--   · 某个定时任务线程卡死 → 其它任务照跑，日志上看不出少了一个
--   · 微信 token 失效 → 推送全部失败
--
-- 做法：每个任务每跑一轮写一行心跳，后台首页按「距上次执行多久」判断状态：
--   超过 2 倍间隔  → 黄（可疑）
--   超过 5 倍间隔  → 红（肯定停了）
--
-- 任务名（TaskName）当前取值：
--   在线巡检 / 数据清理 / 达标率统计 / 报警推送   —— Wsy.Job 的四个任务
--   采集接口                                     —— Wsy.Api 收到上报时更新
-- ============================================================

CREATE TABLE IF NOT EXISTS `SYS_JobHeartbeat` (
    `TaskName`        VARCHAR(50)  NOT NULL COMMENT '任务名，与代码里的 Name 一致',
    `LastRunTime`     DATETIME     NOT NULL COMMENT '最后一次执行时间',
    `IntervalSeconds` INT          NOT NULL DEFAULT 300 COMMENT '预期间隔（秒），后端用它算是否超时',
    `LastSuccess`     TINYINT(1)   NOT NULL DEFAULT 1 COMMENT '最近一次是否成功',
    `Message`         VARCHAR(300) NULL     COMMENT '备注或错误摘要',
    PRIMARY KEY (`TaskName`)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COMMENT = '任务心跳：后台首页据此判断服务是否真在跑';
