/* =============================================================
   迁移脚本：小程序专用账号 + 负责设备分配
   适用：已建库的环境（新建库直接跑 001 + 002 即可）
   说明：可重复执行（幂等）

   背景：
     原来一线人员必须有「账号名 + 密码」才能进小程序，可后台账号属于管理层，
     不该发给现场工人。改为：
       · PasswordHash 允许为空（只做小程序的账号不设密码）
       · AllowWebLogin = 0 表示这个账号登不了 Web 后台，只能在微信小程序里用
       · 小程序用微信「手机号快捷验证」按 Phone 匹配人，所以电话要能查、要唯一
       · SYS_User_Device 记录「这个人负责哪几台设备」，L1 工作人员只看这些设备
   ============================================================= */

USE `wsyweb`;

DROP PROCEDURE IF EXISTS `sp_mini_user_upgrade`;

DELIMITER $$
CREATE PROCEDURE `sp_mini_user_upgrade`()
BEGIN
    /* 密码允许为空：只在小程序里用手机号登录的人不需要密码 */
    IF EXISTS (SELECT 1 FROM information_schema.COLUMNS
                WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'SYS_User'
                  AND COLUMN_NAME = 'PasswordHash' AND IS_NULLABLE = 'NO') THEN
        ALTER TABLE `SYS_User` MODIFY COLUMN `PasswordHash` VARCHAR(64) NULL;
    END IF;

    /* 是否允许登录后台 */
    IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS
                    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'SYS_User'
                      AND COLUMN_NAME = 'AllowWebLogin') THEN
        ALTER TABLE `SYS_User`
            ADD COLUMN `AllowWebLogin` TINYINT NOT NULL DEFAULT 1
            COMMENT '1 允许登录后台 / 0 仅小程序';
    END IF;

    /* 手机号要按号找人，加索引（不设唯一：历史数据可能有空号，业务层再校验唯一） */
    IF NOT EXISTS (SELECT 1 FROM information_schema.STATISTICS
                    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'SYS_User'
                      AND INDEX_NAME = 'IX_SYS_User_Phone') THEN
        CREATE INDEX `IX_SYS_User_Phone` ON `SYS_User` (`Phone`);
    END IF;
END$$
DELIMITER ;

CALL `sp_mini_user_upgrade`();
DROP PROCEDURE `sp_mini_user_upgrade`;

/* 负责设备分配表 */
CREATE TABLE IF NOT EXISTS `SYS_User_Device`
    (
        `Id`         INT AUTO_INCREMENT NOT NULL PRIMARY KEY,
        `UserId`     INT      NOT NULL,
        `DeviceId`   INT      NOT NULL,
        `CreateTime` DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
        UNIQUE KEY `UQ_User_Device` (`UserId`, `DeviceId`),
        KEY `IX_User_Device_Device` (`DeviceId`)
    ) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4
      COMMENT = '用户负责的设备（小程序按此过滤可见范围）';

SELECT '迁移完成：支持仅小程序账号、手机号匹配、设备分配' AS result;
