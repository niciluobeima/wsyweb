/* =============================================================
   迁移脚本：设备在线状态变更记录（在线记录可视化）
   适用：已建库的环境（新建库跑 001 + 002 后再跑本脚本）
   说明：可重复执行（幂等）

   背景：
     原来只有 MON_Device.OnlineStatus 一个当前值，状态一变就覆盖，
     回答不了「昨天掉了几次、每次多久、这个月可用率多少」。
     本表只在状态翻转时写一行（在线→离线、离线→在线），不存心跳：
     26 台设备每天各掉 2 次，一年约 1.9 万行。

   写入方：
     · Wsy.Job  DeviceStatusWorker  超时判离线时写 Status=0
     · Wsy.Api  CollectService      掉线设备重新上报时写 Status=1
   ============================================================= */

USE `wsyweb`;

CREATE TABLE IF NOT EXISTS `MON_DeviceStatusLog`
    (
        `Id`         INT      AUTO_INCREMENT NOT NULL PRIMARY KEY,
        `DeviceId`   INT      NOT NULL,
        `Status`     TINYINT  NOT NULL COMMENT '1 上线 / 0 离线',
        `ChangeTime` DATETIME NOT NULL COMMENT '状态变化时间',
        KEY `IX_StatusLog_Device` (`DeviceId`, `ChangeTime`),
        KEY `IX_StatusLog_Time` (`ChangeTime`)
    ) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4
      COMMENT = '设备在线状态变更记录（只在状态翻转时写一行）';

/* 菜单：在线记录（放在实时数据之后、报警管理之前） */
INSERT IGNORE INTO `SYS_Menu` (`Id`, `ParentId`, `MenuName`, `Url`, `MenuType`, `PermissionCode`, `Icon`, `Sort`, `Status`)
VALUES (11, 0, '在线记录', '/Online/Index', 1, 'online:view', 'bi-activity', 5, 1);

/* 三个内置角色都给查看权限 */
INSERT IGNORE INTO `SYS_Role_Menu` (`RoleId`, `MenuId`) VALUES (1, 11);
INSERT IGNORE INTO `SYS_Role_Menu` (`RoleId`, `MenuId`) VALUES (4, 11);
INSERT IGNORE INTO `SYS_Role_Menu` (`RoleId`, `MenuId`) VALUES (5, 11);

SELECT '迁移完成：MON_DeviceStatusLog 已创建，在线记录菜单已授权' AS result;
