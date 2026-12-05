/* =============================================================
   迁移脚本：实时表增加「人工锁定」字段
   适用：已建库的环境（新建库直接跑 001_CreateTables_mysql.sql 即可，已含这三列）
   说明：可重复执行（幂等，列已存在会跳过）
   背景：传感器 1 秒一报，实时表每条上报都覆盖 Value，
         人工改的读数会立刻被冲掉。加这三列后，人工改过的行标记 IsManual=1，
         采集接口不再覆盖它，等人工点「恢复实测值」再清标记回到自动跟随。
   ============================================================= */

USE `wsyweb`;

/* ---------- 1. 加列（MySQL 8.0 不支持 ADD COLUMN IF NOT EXISTS，用存储过程判断） ---------- */
DROP PROCEDURE IF EXISTS `sp_add_manual_cols`;

DELIMITER $$
CREATE PROCEDURE `sp_add_manual_cols`()
BEGIN
    IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS
                    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'MON_Data' AND COLUMN_NAME = 'IsManual') THEN
        ALTER TABLE `MON_Data`
            ADD COLUMN `IsManual` TINYINT NOT NULL DEFAULT 0 COMMENT '1=人工锁定，传感器上报不覆盖';
    END IF;

    IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS
                    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'MON_Data' AND COLUMN_NAME = 'ManualTime') THEN
        ALTER TABLE `MON_Data` ADD COLUMN `ManualTime` DATETIME NULL COMMENT '人工修改时间';
    END IF;

    IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS
                    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'MON_Data' AND COLUMN_NAME = 'ManualBy') THEN
        ALTER TABLE `MON_Data` ADD COLUMN `ManualBy` VARCHAR(50) NULL COMMENT '人工修改人';
    END IF;
END$$
DELIMITER ;

CALL `sp_add_manual_cols`();
DROP PROCEDURE `sp_add_manual_cols`;

SELECT '迁移完成：MON_Data 已具备人工锁定能力（IsManual / ManualTime / ManualBy）' AS result;
