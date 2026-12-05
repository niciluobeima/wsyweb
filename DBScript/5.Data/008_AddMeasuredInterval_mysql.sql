/* =============================================================
   迁移脚本：设备表增加「实测上报周期」
   适用：已建库的环境（新建库直接跑 001_CreateTables_mysql.sql 即可，已含该列）
   说明：可重复执行（幂等，列已存在会跳过）

   背景：
     UploadIntervalSeconds    = 软件（上位机）给设备设的周期，人工填，将来由下发通道写给设备
     MeasuredIntervalSeconds  = 采集服务按设备实际到达间隔自动测算，只读
   两个值不一致，说明「设定值没下发成功」或「设备没按设定在报」，现场一眼就能看出来。
   ============================================================= */

USE `wsyweb`;

DROP PROCEDURE IF EXISTS `sp_add_measured_interval`;

DELIMITER $$
CREATE PROCEDURE `sp_add_measured_interval`()
BEGIN
    IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS
                    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'MON_Device'
                      AND COLUMN_NAME = 'MeasuredIntervalSeconds') THEN
        ALTER TABLE `MON_Device`
            ADD COLUMN `MeasuredIntervalSeconds` INT NULL
            COMMENT '采集服务按实际上报间隔自动测算的周期（秒），只读';
    END IF;
END$$
DELIMITER ;

CALL `sp_add_measured_interval`();
DROP PROCEDURE `sp_add_measured_interval`;

SELECT '迁移完成：MON_Device 已增加 MeasuredIntervalSeconds（实测上报周期）' AS result;
