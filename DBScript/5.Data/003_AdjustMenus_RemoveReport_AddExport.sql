/* =============================================================
   迁移脚本：下线「报表统计」，为「历史数据 / 报警管理」加导出按钮权限
   适用：已执行过 002_SeedData.sql 的存量库（新建库直接跑 001+002 即可）
   说明：可重复执行（幂等）
   ============================================================= */

USE [WsyDb];
GO

/* ---------- 1. 删报表相关菜单 ----------
   5    = 报表统计页面（report:view）
   1002 = 导出报表按钮（report:export）
   连带清掉角色授权，否则角色权限页回显会挂空节点 */
DELETE FROM SYS_Role_Menu WHERE MenuId IN (5, 1002);
DELETE FROM SYS_Menu WHERE Id IN (5, 1002) OR PermissionCode IN ('report:view', 'report:export');
GO

/* ---------- 2. 新增导出按钮权限 ---------- */
IF NOT EXISTS (SELECT 1 FROM SYS_Menu WHERE PermissionCode = 'data:export')
BEGIN
    SET IDENTITY_INSERT SYS_Menu ON;
    INSERT INTO SYS_Menu (Id, ParentId, MenuName, Url, Icon, Sort, MenuType, PermissionCode, Status, Remark) VALUES
    (1015, 3, N'导出历史数据', NULL, NULL, 1, 2, 'data:export', 1, NULL);
    SET IDENTITY_INSERT SYS_Menu OFF;
END
GO

IF NOT EXISTS (SELECT 1 FROM SYS_Menu WHERE PermissionCode = 'alarm:export')
BEGIN
    SET IDENTITY_INSERT SYS_Menu ON;
    INSERT INTO SYS_Menu (Id, ParentId, MenuName, Url, Icon, Sort, MenuType, PermissionCode, Status, Remark) VALUES
    (1016, 4, N'导出报警记录', NULL, NULL, 2, 2, 'alarm:export', 1, NULL);
    SET IDENTITY_INSERT SYS_Menu OFF;
END
GO

/* ---------- 3. 角色授权 ----------
   超级管理员(1)：补全部菜单（含新按钮），保持全量授权
   值班员(2)：给两个导出按钮
   查看者(3)：不给导出，保持只读                                     */
INSERT INTO SYS_Role_Menu (RoleId, MenuId)
SELECT 1, m.Id FROM SYS_Menu m
WHERE NOT EXISTS (SELECT 1 FROM SYS_Role_Menu x WHERE x.RoleId = 1 AND x.MenuId = m.Id);
GO

INSERT INTO SYS_Role_Menu (RoleId, MenuId)
SELECT 2, m.Id FROM SYS_Menu m
WHERE m.PermissionCode IN ('data:export', 'alarm:export')
  AND NOT EXISTS (SELECT 1 FROM SYS_Role_Menu x WHERE x.RoleId = 2 AND x.MenuId = m.Id);
GO

PRINT '迁移完成：报表统计已下线，历史数据 / 报警管理已具备导出权限。';
GO
