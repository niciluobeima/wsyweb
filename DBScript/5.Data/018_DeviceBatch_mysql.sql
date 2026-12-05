-- ============================================================
-- 设备批量改阈值 / 导入导出 —— 按钮级权限
-- 作用：新增三个权限码，让角色可以单独授权
--   device:batch   批量改阈值
--   device:import  导入设备
--   device:export  导出设备
-- 说明：幂等，可重复执行；超级管理员（RoleCode=Admin）不受菜单授权限制，无需额外绑定
-- 执行时机：在 016_DeviceCommand_mysql.sql 之后
-- ============================================================
USE wsyweb;

-- 先清掉旧的同名权限（含角色绑定），保证重复执行不会产生重复菜单
DELETE rm FROM sys_role_menu rm
INNER JOIN sys_menu m ON m.Id = rm.MenuId
WHERE m.PermissionCode IN ('device:batch', 'device:import', 'device:export');

DELETE FROM sys_menu
WHERE PermissionCode IN ('device:batch', 'device:import', 'device:export');

-- ParentId = 6 是「设备管理」菜单，MenuType = 2 表示按钮级权限
INSERT INTO sys_menu (ParentId, MenuName, Url, Icon, Sort, MenuType, PermissionCode, Status, Remark) VALUES
(6, '批量改阈值', NULL, NULL, 4, 2, 'device:batch',  1, '设备列表勾选多台后统一设置某个指标的阈值'),
(6, '导入设备',   NULL, NULL, 5, 2, 'device:import', 1, 'Excel 批量导入设备与指标配置'),
(6, '导出设备',   NULL, NULL, 6, 2, 'device:export', 1, '导出设备与指标配置为 Excel');
