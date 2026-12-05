-- ============================================================
-- 024 小程序用户可管：注册时间
--
-- 历史说明：
--   本脚本原本还加过 SYS_LoginLog.Source（区分 Web / 小程序登录）。
--   2026-11-21 决定不做"登录记录 / 登录次数"这个功能，字段已从库里删除，
--   脚本里对应的部分也去掉了 —— 保持脚本与最终结构一致，避免重新部署又建回来。
--
-- 当前只做一件事：SYS_User 加 CreateTime（注册时间）。
--   后台建号时写入；小程序首次登录时也用 IFNULL(CreateTime, NOW()) 兜底。
--   老数据留 NULL，后台显示「—」（编个假时间反而误导）。
--
-- 可重复执行。
-- ============================================================

USE `wsyweb`;

SET @col = (SELECT COUNT(*) FROM information_schema.columns
            WHERE table_schema = DATABASE() AND table_name = 'SYS_User' AND column_name = 'CreateTime');

SET @sql = IF(@col = 0,
    'ALTER TABLE `SYS_User` ADD COLUMN `CreateTime` DATETIME NULL DEFAULT CURRENT_TIMESTAMP COMMENT ''创建时间（后台建号或小程序首次登录）''',
    'SELECT ''SYS_User.CreateTime 已存在'' AS info');
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;

-- 补一条 025 的反向记录：如果某台机器上还留着 Source 列（执行过旧的 024），这里顺手删掉。
SET @col2 = (SELECT COUNT(*) FROM information_schema.columns
             WHERE table_schema = DATABASE() AND table_name = 'SYS_LoginLog' AND column_name = 'Source');

SET @sql2 = IF(@col2 > 0,
    'ALTER TABLE `SYS_LoginLog` DROP COLUMN `Source`',
    'SELECT ''SYS_LoginLog.Source 已不存在'' AS info');
PREPARE stmt2 FROM @sql2; EXECUTE stmt2; DEALLOCATE PREPARE stmt2;

SELECT '024 迁移完成' AS result;
