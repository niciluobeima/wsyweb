/* =============================================================
   迁移脚本：新增「修改设备读数」权限（data:edit）
   适用：已建库的环境（新建库直接跑 002_SeedData_mysql.sql 即可，已含本条）
   说明：可重复执行（幂等）
   背景：实时数据页点指标值可直接改设备当前显示的读数，属于功能权限，
         挂在「实时数据」菜单下，可在「角色权限」里勾选授予其他角色。
   ============================================================= */

USE `wsyweb`;

/* ---------- 1. 建权限项（ParentId=2 实时数据，MenuType=2 按钮） ---------- */
INSERT IGNORE INTO `SYS_Menu`
    (`Id`, `ParentId`, `MenuName`, `Url`, `Icon`, `Sort`, `MenuType`, `PermissionCode`, `Status`, `Remark`)
VALUES
    (2014, 2, '修改设备读数', NULL, NULL, 1, 2, 'data:edit', 1,
     '母账户可修改设备当前显示的读数，可在角色权限里授予其他角色');

/* 存量库若早期把它挂在「历史数据」下，这里纠回「实时数据」 */
UPDATE `SYS_Menu`
   SET `ParentId` = 2, `MenuName` = '修改设备读数', `Sort` = 1, `MenuType` = 2
 WHERE `PermissionCode` = 'data:edit' AND `ParentId` <> 2;

/* ---------- 2. 超级管理员补授权（角色 1 代码里已全放行，这里只为页面回显） ---------- */
INSERT IGNORE INTO `SYS_Role_Menu` (`RoleId`, `MenuId`)
SELECT 1, m.`Id` FROM `SYS_Menu` m WHERE m.`PermissionCode` = 'data:edit';

/* 值班员(2)、查看者(3) 默认不给修改权，需要时在角色权限页手动勾选 */

SELECT '迁移完成：已新增权限 data:edit（实时数据 → 修改设备读数）' AS result;
