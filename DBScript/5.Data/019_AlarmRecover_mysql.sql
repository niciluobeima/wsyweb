-- ============================================================
-- 报警自动恢复（MySQL）
-- 作用：数值回到正常范围并持续若干次后，自动把报警置为「已恢复」，
--       停止向上级升级推送，避免温度早就正常了上级还在收超温警报。
-- 说明：幂等，可重复执行
-- 执行时机：在 018_DeviceBatch_mysql.sql 之后
-- ============================================================
USE wsyweb;

-- 1) MON_Alarm 增加三个字段（MySQL 8 没有 ADD COLUMN IF NOT EXISTS，查 information_schema 判断）
SET @exist := (SELECT COUNT(*) FROM information_schema.COLUMNS
               WHERE TABLE_SCHEMA = 'wsyweb' AND TABLE_NAME = 'mon_alarm' AND COLUMN_NAME = 'RecoverTime');
SET @sql := IF(@exist = 0,
    'ALTER TABLE mon_alarm ADD COLUMN RecoverTime datetime NULL COMMENT ''恢复正常的时间（系统自动恢复时写入）''',
    'SELECT 1');
PREPARE s FROM @sql; EXECUTE s; DEALLOCATE PREPARE s;

SET @exist := (SELECT COUNT(*) FROM information_schema.COLUMNS
               WHERE TABLE_SCHEMA = 'wsyweb' AND TABLE_NAME = 'mon_alarm' AND COLUMN_NAME = 'RecoverValue');
SET @sql := IF(@exist = 0,
    'ALTER TABLE mon_alarm ADD COLUMN RecoverValue decimal(18,3) NULL COMMENT ''判定恢复时的实测值''',
    'SELECT 1');
PREPARE s FROM @sql; EXECUTE s; DEALLOCATE PREPARE s;

SET @exist := (SELECT COUNT(*) FROM information_schema.COLUMNS
               WHERE TABLE_SCHEMA = 'wsyweb' AND TABLE_NAME = 'mon_alarm' AND COLUMN_NAME = 'NormalCount');
SET @sql := IF(@exist = 0,
    'ALTER TABLE mon_alarm ADD COLUMN NormalCount int NOT NULL DEFAULT 0 COMMENT ''连续正常读数次数（防抖，够次数才真正恢复）''',
    'SELECT 1');
PREPARE s FROM @sql; EXECUTE s; DEALLOCATE PREPARE s;

-- 2) 自动恢复的触发次数：连续这么多次正常读数才恢复
--    0 = 关闭自动恢复（回到纯人工确认）
INSERT INTO sys_config (ConfigKey, ConfigValue, Remark, UpdateTime)
SELECT 'Alarm.RecoverNormalCount', '3',
       '连续多少次正常读数后自动恢复报警，0 表示关闭自动恢复',
       NOW()
FROM DUAL
WHERE NOT EXISTS (SELECT 1 FROM sys_config WHERE ConfigKey = 'Alarm.RecoverNormalCount');

-- 3) Status 的取值含义更新到表注释里，便于交接
ALTER TABLE mon_alarm MODIFY COLUMN Status int NOT NULL DEFAULT 0 COMMENT '0 未处理 / 1 已处理 / 2 已忽略 / 3 已恢复（系统自动）';
