-- ============================================================
-- 022 小程序订阅用户菜单
--
-- 背景：MON_Subscriber 表一直只有 Api 在写（用户在小程序点「订阅报警通知」），
-- 后台没有任何入口，导致：
--   · 用户说"订阅了却没收到通知"，运维没法查（额度是不是已经用完）
--   · 想清理无效订阅只能进数据库敲 SQL
--
-- 本脚本只加菜单，表结构不动（MON_Subscriber 早已存在）。
-- 可重复执行。
-- ============================================================

USE `wsyweb`;

/* ---------- 1. 菜单项（挂在「监控中心」下，和报警管理、推送日志同组） ---------- */

SET @menuId = (SELECT Id FROM SYS_Menu WHERE PermissionCode = 'subscriber:view' LIMIT 1);

INSERT INTO SYS_Menu (ParentId, MenuName, Url, Icon, Sort, MenuType, PermissionCode, Status, Remark)
SELECT 9001, '订阅用户', '/Subscriber/Index', 'bi bi-person-check', 8, 1, 'subscriber:view', 1,
       '小程序订阅报警通知的用户，含剩余推送次数'
FROM DUAL
WHERE @menuId IS NULL;

SET @menuId = (SELECT Id FROM SYS_Menu WHERE PermissionCode = 'subscriber:view' LIMIT 1);

/* ---------- 2. 按钮权限 ---------- */

SET @btnId = (SELECT Id FROM SYS_Menu WHERE PermissionCode = 'subscriber:delete' LIMIT 1);

INSERT INTO SYS_Menu (ParentId, MenuName, Url, Icon, Sort, MenuType, PermissionCode, Status, Remark)
SELECT @menuId, '解除订阅', NULL, NULL, 1, 2, 'subscriber:delete', 1, NULL
FROM DUAL
WHERE @btnId IS NULL;

SET @btnId = (SELECT Id FROM SYS_Menu WHERE PermissionCode = 'subscriber:delete' LIMIT 1);

/* ---------- 3. 授权：超级管理员 + 值班人员（值班的要能解绑，但不该能删用户） ---------- */

INSERT INTO SYS_Role_Menu (RoleId, MenuId)
SELECT r.Id, m.Id
FROM SYS_Role r
CROSS JOIN SYS_Menu m
WHERE r.Id IN (1, 5)
  AND m.Id IN (@menuId, @btnId)
  AND NOT EXISTS (
      SELECT 1 FROM SYS_Role_Menu rm WHERE rm.RoleId = r.Id AND rm.MenuId = m.Id
  );

SELECT '订阅用户菜单已就绪' AS result,
       @menuId AS 菜单Id,
       @btnId AS 按钮Id;
