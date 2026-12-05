/* =============================================================
   迁移脚本：历史数据聚合 + 推送日志页 + 数据修改记录页
   适用：已建库的环境（新建库跑 001 + 002 + 011 后再跑本脚本）
   说明：可重复执行（幂等）

   本脚本只做菜单授权，表结构在原有表里已经有：
     · 历史聚合   —— 复用 MON_DataHistory，新增按小时/天的分组查询（不需要新表）
     · 推送日志   —— 复用 MON_PushLog（作业一直在写，之前没有界面）
     · 数据修改   —— 复用 MON_DataEditLog（只写不读，现在有界面可查）

   菜单挂载：
     数据修改记录 → 监控中心(9001) 下面，和「历史数据」并列，权限 data:edit
     推送日志     → 监控中心(9001) 下面，和「报警管理」并列，权限 alarm:view

   注：013 把导航改成了「分类 + 功能」两级结构（监控中心 / 设备与区域 / 系统设置），
       这两个页面是独立功能页，所以挂在分类节点下而不是挂在历史数据、报警管理下面。
   ============================================================= */

USE `wsyweb`;

INSERT INTO `SYS_Menu` (`Id`, `ParentId`, `MenuName`, `Url`, `MenuType`, `PermissionCode`, `Icon`, `Sort`, `Status`)
VALUES (4001, 9001, '数据修改记录', '/Data/EditLogs', 1, 'data:edit', 'bi-pencil-square', 3, 1)
ON DUPLICATE KEY UPDATE `ParentId` = 9001, `Sort` = 3;

INSERT INTO `SYS_Menu` (`Id`, `ParentId`, `MenuName`, `Url`, `MenuType`, `PermissionCode`, `Icon`, `Sort`, `Status`)
VALUES (4002, 9001, '推送日志', '/Alarm/PushLogs', 1, 'alarm:view', 'bi-send-check', 6, 1)
ON DUPLICATE KEY UPDATE `ParentId` = 9001, `Sort` = 6;

/* 超级管理员两个都能看；值班人员能看推送日志（排障用） */
INSERT IGNORE INTO `SYS_Role_Menu` (`RoleId`, `MenuId`) VALUES (1, 4001);
INSERT IGNORE INTO `SYS_Role_Menu` (`RoleId`, `MenuId`) VALUES (1, 4002);
INSERT IGNORE INTO `SYS_Role_Menu` (`RoleId`, `MenuId`) VALUES (5, 4002);

SELECT '迁移完成：新增「数据修改记录」「推送日志」两个菜单' AS result;
SELECT `Id`, `ParentId`, `MenuName`, `Url` FROM `SYS_Menu` WHERE `Id` IN (4001, 4002);
