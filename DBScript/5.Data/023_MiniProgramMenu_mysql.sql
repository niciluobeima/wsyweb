-- ============================================================
-- 023 小程序管理菜单
--
-- 把原先散在三处的小程序相关内容集中：
--   · AppId / AppSecret / 模板 Id（原在「参数配置」里混着）
--   · 谁绑定了小程序（原在「用户管理」里看不出来）
--   · 订阅明细（已有「订阅用户」页，这里只给统计和跳转）
--
-- 本脚本只加菜单；「参数配置」那三项在代码里已经移除（见 SystemController.Config 的 keys）。
-- 可重复执行。
-- ============================================================

USE `wsyweb`;

/* ---------- 1. 菜单项（系统设置下） ---------- */

SET @menuId = (SELECT Id FROM SYS_Menu WHERE PermissionCode = 'miniprogram:view' LIMIT 1);

INSERT INTO SYS_Menu (ParentId, MenuName, Url, Icon, Sort, MenuType, PermissionCode, Status, Remark)
SELECT 10, '小程序管理', '/MiniProgram/Index', 'bi bi-phone', 9, 1, 'miniprogram:view', 1,
       '小程序 AppId/Secret/模板 Id 配置，以及绑定了小程序的用户'
FROM DUAL
WHERE @menuId IS NULL;

SET @menuId = (SELECT Id FROM SYS_Menu WHERE PermissionCode = 'miniprogram:view' LIMIT 1);

/* ---------- 2. 按钮权限 ---------- */

SET @btnId = (SELECT Id FROM SYS_Menu WHERE PermissionCode = 'miniprogram:edit' LIMIT 1);

INSERT INTO SYS_Menu (ParentId, MenuName, Url, Icon, Sort, MenuType, PermissionCode, Status, Remark)
SELECT @menuId, '修改配置', NULL, NULL, 1, 2, 'miniprogram:edit', 1, NULL
FROM DUAL
WHERE @btnId IS NULL;

SET @btnId = (SELECT Id FROM SYS_Menu WHERE PermissionCode = 'miniprogram:edit' LIMIT 1);

/* ---------- 3. 授权：只有超级管理员能改小程序密钥，值班人员看都看不到 ---------- */

INSERT INTO SYS_Role_Menu (RoleId, MenuId)
SELECT r.Id, m.Id
FROM SYS_Role r
CROSS JOIN SYS_Menu m
WHERE r.Id = 1
  AND m.Id IN (@menuId, @btnId)
  AND NOT EXISTS (
      SELECT 1 FROM SYS_Role_Menu rm WHERE rm.RoleId = r.Id AND rm.MenuId = m.Id
  );


/* ---------- 4. 补一个配置项：报警通知点击后跳转的页面 ----------
   这个键以前代码里有读、但表里没建，靠 GetConfig 的默认值兜着。
   预置一条记录，运维在数据库里能直接看到，也不用等第一次保存才出现。 */

INSERT INTO SYS_Config (ConfigKey, ConfigValue, Remark, UpdateTime)
SELECT 'Mini.AlarmPage', 'pages/alarm/detail', '小程序报警通知点击后跳转的页面路径', NOW()
FROM DUAL
WHERE NOT EXISTS (SELECT 1 FROM SYS_Config WHERE ConfigKey = 'Mini.AlarmPage');

SELECT '小程序管理菜单已就绪' AS result, @menuId AS 菜单Id, @btnId AS 按钮Id;
