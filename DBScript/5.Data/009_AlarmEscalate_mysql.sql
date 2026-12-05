/* =============================================================
   迁移脚本：报警逐级升级推送
   适用：已建库的环境（新建库直接跑 001 + 002 即可，已含两列与 20 分钟间隔）
   说明：可重复执行（幂等）

   背景：
     原来 AlarmPushWorker 把报警一次性推给所有订阅者，不分层级。
     现在按 SYS_AlertLevel 逐级升级：L1 收 → 20 分钟没处理 → L2 → 20 分钟 → L3 → 停。
     升级间隔在「系统设置 → 报警层级」里改，改完下一轮推送就生效，不用重启。

   新增字段（MON_Alarm）：
     NotifyLevelId  已推到哪个层级（SYS_AlertLevel.Id），null = 还没推过
     NotifyTime     本级推送时间，升级间隔从这里算
   ============================================================= */

USE `wsyweb`;

DROP PROCEDURE IF EXISTS `sp_add_alarm_notify_cols`;

DELIMITER $$
CREATE PROCEDURE `sp_add_alarm_notify_cols`()
BEGIN
    IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS
                    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'MON_Alarm'
                      AND COLUMN_NAME = 'NotifyLevelId') THEN
        ALTER TABLE `MON_Alarm`
            ADD COLUMN `NotifyLevelId` INT NULL COMMENT '当前已推送到的层级 SYS_AlertLevel.Id';
    END IF;

    IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS
                    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'MON_Alarm'
                      AND COLUMN_NAME = 'NotifyTime') THEN
        ALTER TABLE `MON_Alarm`
            ADD COLUMN `NotifyTime` DATETIME NULL COMMENT '本级推送时间，用于算升级间隔';
    END IF;
END$$
DELIMITER ;

CALL `sp_add_alarm_notify_cols`();
DROP PROCEDURE `sp_add_alarm_notify_cols`;

/* 把升级间隔统一成 20 分钟（领导层 0 = 不再升级） */
UPDATE `SYS_AlertLevel` SET `EscalateMinutes` = 20 WHERE `SortOrder` IN (1, 2);
UPDATE `SYS_AlertLevel` SET `EscalateMinutes` = 0  WHERE `SortOrder` = 3;

SELECT '迁移完成：报警支持逐级升级推送（L1/L2 各等 20 分钟，L3 到顶）' AS result;
SELECT `Id`, `LevelName`, `SortOrder`, `EscalateMinutes` FROM `SYS_AlertLevel` ORDER BY `SortOrder`;
