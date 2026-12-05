/* =============================================================
   迁移脚本：左侧导航改为「分类 + 功能」两级结构
   适用：已建库的环境（新建库跑 001 + 002 + 011 + 012 后再跑本脚本）
   说明：可重复执行（幂等）

   改造前的问题：
     10 个一级菜单平铺，只有「系统设置」带子项，视觉上分不出业务板块。

   改造后：
     首页概览                        一级，独立页面
     监控中心        ↓ 分类
         实时数据 / 历史数据 / 数据修改记录 / 在线记录 / 报警管理 / 推送日志
     设备与区域      ↓ 分类
         设备管理 / 设备型号 / 监测类型 / 区域管理
     系统设置        ↓ 分类
         系统概览 / 用户管理 / 角色权限 / 菜单管理 / 企业信息 /
         参数配置 / 登录日志 / 操作日志 / 报警层级

   关键点：分类节点 Url 为空，渲染成「点击只展开/收起」的分组标题；
           子节点都有 Url，是可点击的页面入口。
   原「历史数据」下面的数据修改记录、「报警管理」下面的推送日志
   一并上提到「监控中心」，因为它们和父级是并列关系而不是子级关系。
   ============================================================= */

USE `wsyweb`;

/* ---------- 1. 新增两个分类节点 ---------- */

INSERT INTO `SYS_Menu` (`Id`, `ParentId`, `MenuName`, `Url`, `Icon`, `Sort`, `MenuType`, `PermissionCode`, `Status`, `Remark`)
VALUES (9001, 0, '监控中心', NULL, 'bi-grid-1x2-fill', 2, 1, NULL, 1, '导航分类，不对应页面')
ON DUPLICATE KEY UPDATE `MenuName` = '监控中心', `ParentId` = 0, `Url` = NULL,
                        `Icon` = 'bi-grid-1x2-fill', `Sort` = 2, `MenuType` = 1, `Status` = 1;

INSERT INTO `SYS_Menu` (`Id`, `ParentId`, `MenuName`, `Url`, `Icon`, `Sort`, `MenuType`, `PermissionCode`, `Status`, `Remark`)
VALUES (9002, 0, '设备与区域', NULL, 'bi-hdd-stack', 3, 1, NULL, 1, '导航分类，不对应页面')
ON DUPLICATE KEY UPDATE `MenuName` = '设备与区域', `ParentId` = 0, `Url` = NULL,
                        `Icon` = 'bi-hdd-stack', `Sort` = 3, `MenuType` = 1, `Status` = 1;

/* ---------- 2. 「系统设置」改成纯分类，原概览页下沉为子项 ---------- */

UPDATE `SYS_Menu` SET `Url` = NULL, `Sort` = 4, `Remark` = '导航分类，不对应页面' WHERE `Id` = 10;

INSERT INTO `SYS_Menu` (`Id`, `ParentId`, `MenuName`, `Url`, `Icon`, `Sort`, `MenuType`, `PermissionCode`, `Status`, `Remark`)
VALUES (108, 10, '系统概览', '/System/Index', 'bi-info-circle', 1, 1, 'system:view', 1, NULL)
ON DUPLICATE KEY UPDATE `ParentId` = 10, `Url` = '/System/Index', `Icon` = 'bi-info-circle',
                        `Sort` = 1, `MenuType` = 1, `Status` = 1;

/* ---------- 3. 把功能菜单重挂到分类下 ---------- */

/* 监控中心：按「看数据 → 查记录 → 处理报警」的顺序排 */
UPDATE `SYS_Menu` SET `ParentId` = 9001, `Sort` = 1 WHERE `Id` = 2;    /* 实时数据 */
UPDATE `SYS_Menu` SET `ParentId` = 9001, `Sort` = 2 WHERE `Id` = 3;    /* 历史数据 */
UPDATE `SYS_Menu` SET `ParentId` = 9001, `Sort` = 3 WHERE `Id` = 4001; /* 数据修改记录 */
UPDATE `SYS_Menu` SET `ParentId` = 9001, `Sort` = 4 WHERE `Id` = 11;   /* 在线记录 */
UPDATE `SYS_Menu` SET `ParentId` = 9001, `Sort` = 5 WHERE `Id` = 4;    /* 报警管理 */
UPDATE `SYS_Menu` SET `ParentId` = 9001, `Sort` = 6 WHERE `Id` = 4002; /* 推送日志 */

/* 设备与区域 */
UPDATE `SYS_Menu` SET `ParentId` = 9002, `Sort` = 1 WHERE `Id` = 6; /* 设备管理 */
UPDATE `SYS_Menu` SET `ParentId` = 9002, `Sort` = 2 WHERE `Id` = 7; /* 设备型号 */
UPDATE `SYS_Menu` SET `ParentId` = 9002, `Sort` = 3 WHERE `Id` = 8; /* 监测类型 */
UPDATE `SYS_Menu` SET `ParentId` = 9002, `Sort` = 4 WHERE `Id` = 9; /* 区域管理 */

/* 系统设置：原来的子项整体后移一位，给「系统概览」让出首位 */
UPDATE `SYS_Menu` SET `Sort` = 2 WHERE `Id` = 101; /* 用户管理 */
UPDATE `SYS_Menu` SET `Sort` = 3 WHERE `Id` = 102; /* 角色权限 */
UPDATE `SYS_Menu` SET `Sort` = 4 WHERE `Id` = 103; /* 菜单管理 */
UPDATE `SYS_Menu` SET `Sort` = 5 WHERE `Id` = 104; /* 企业信息 */
UPDATE `SYS_Menu` SET `Sort` = 6 WHERE `Id` = 105; /* 参数配置 */
UPDATE `SYS_Menu` SET `Sort` = 7 WHERE `Id` = 106; /* 登录日志 */
UPDATE `SYS_Menu` SET `Sort` = 8 WHERE `Id` = 107; /* 操作日志 */
UPDATE `SYS_Menu` SET `Sort` = 9 WHERE `Id` = 2011; /* 报警层级 */

/* ---------- 4. 分类节点的角色授权 ----------
   非管理员用户的菜单由 SYS_Role_Menu 决定，虽然取菜单时会自动向上补父级，
   但显式授权能让「角色权限」页面的勾选状态看得懂。 */

INSERT IGNORE INTO `SYS_Role_Menu` (`RoleId`, `MenuId`)
    SELECT r.`Id`, m.`Id` FROM `SYS_Role` r CROSS JOIN `SYS_Menu` m
    WHERE m.`Id` IN (9001, 9002, 108);

/* ---------- 5. 结果自检 ---------- */

SELECT `Id`, `ParentId`, `MenuName`, `Url`, `Sort` FROM `SYS_Menu`
WHERE `MenuType` = 1 AND `Status` = 1
ORDER BY `ParentId`, `Sort`;
