/* =============================================================
   初始化数据（MySQL 版）
   数据库：wsyweb
   说明：INSERT IGNORE，重复执行不会插重复数据
   ============================================================= */

/* =============================================================
   初始化数据脚本
   内容：企业信息、角色、admin 账号、菜单权限树、监测类型字典、
         示例区域/型号/设备/指标/实时数据、系统参数
   说明：可重复执行，已有数据时整段跳过。
   默认账号：admin / admin123（首次登录后请立刻修改）
   ============================================================= */

USE `wsyweb`;

/* ---------- 1. 企业信息 ---------- */
INSERT INTO SYS_Company (`CompanyName`, `ShortName`, `Logo`, `Contact`, `Phone`, `Address`, `Remark`, `CreateTime`)
SELECT 'XX 工厂环境监测系统', '环境监测', '/Content/images/logo.png',
            '管理员', '', '', '请在「系统设置 - 企业信息」中修改为实际信息', NOW()
FROM DUAL WHERE NOT EXISTS (SELECT 1 FROM SYS_Company);

/* ---------- 2. 角色 ---------- */
INSERT IGNORE INTO SYS_Role (`Id`, `RoleName`, `RoleCode`, `Sort`, `Status`, `Remark`, `CreateTime`) VALUES
    (1, '超级管理员', 'Admin',    1, 1, '拥有全部权限，不受菜单授权限制', NOW()),
    (2, '值班员',     'Operator', 2, 1, '可查看数据、处理报警、导出数据', NOW()),
    (3, '查看者',     'Viewer',   3, 1, '只读，不能修改任何数据', NOW());

/* ---------- 3. 用户 ---------- */
/* admin123 的 SHA256（盐：Wsy@2026#EnvMon） */
INSERT IGNORE INTO SYS_User (`UserName`, `PasswordHash`, `RealName`, `Phone`, `Status`, `CreateTime`, `Remark`)
    VALUES ('admin', '92E96694592117328FDD627BD4D18FEC32F70932AF244625CCF4AA7205D19778',
            '系统管理员', '', 1, NOW(), '内置超级管理员，请及时修改默认密码');

INSERT IGNORE INTO SYS_User_Role (`UserId`, `RoleId`)
    SELECT u.Id, 1 FROM SYS_User u WHERE u.UserName = 'admin';

/* ---------- 4. 菜单 / 按钮权限树 ----------
   MenuType：1=菜单（左侧可见）  2=按钮（页面用 PermissionCode 判断）
   Id 规则：导航分类 9001~，主菜单 1~99，二级菜单 101~，按钮 1001~

   结构说明（左侧导航就按这个渲染）：
     首页概览                      一级，独立页面
     监控中心 / 设备与区域 / 系统设置   一级，分类节点（Url 为 NULL → 点击只展开收起）
     各分类下面挂具体的功能页面
   分类节点不填 PermissionCode，非管理员的可见性由子菜单授权自动向上补父级得到。 */
INSERT IGNORE INTO SYS_Menu (`Id`, `ParentId`, `MenuName`, `Url`, `Icon`, `Sort`, `MenuType`, `PermissionCode`, `Status`, `Remark`) VALUES
    -- 一级：独立页面
    (1,  0, '首页概览', '/Home/Index',        'bi-speedometer2',        1, 1, 'home:view',     1, NULL),

    -- 一级：分类节点
    (9001, 0, '监控中心',   NULL,             'bi-grid-1x2-fill',       2, 1, NULL,            1, '导航分类，不对应页面'),
    (9002, 0, '设备与区域', NULL,             'bi-hdd-stack',           3, 1, NULL,            1, '导航分类，不对应页面'),
    (10,   0, '系统设置',   NULL,             'bi-gear',                4, 1, NULL,            1, '导航分类，不对应页面'),

    -- 监控中心
    (2,  9001, '实时数据',     '/Data/Realtime',  'bi-broadcast',        1, 1, 'data:realtime', 1, NULL),
    (3,  9001, '历史数据',     '/Data/History',   'bi-graph-up',         2, 1, 'data:history',  1, NULL),
    (11, 9001, '在线记录',     '/Online/Index',   'bi-clock-history',    4, 1, 'online:view',   1, NULL),
    (4,  9001, '报警管理',     '/Alarm/Index',    'bi-bell',             5, 1, 'alarm:view',    1, NULL),

    -- 设备与区域
    (6,  9002, '设备管理', '/Device/Index',     'bi-cpu',                1, 1, 'device:view',   1, NULL),
    (7,  9002, '设备型号', '/DeviceType/Index', 'bi-hdd-network',        2, 1, 'devicetype:view', 1, NULL),
    (8,  9002, '监测类型', '/MonType/Index',    'bi-thermometer-half',   3, 1, 'montype:view',  1, NULL),
    (9,  9002, '区域管理', '/Area/Index',       'bi-diagram-3',          4, 1, 'area:view',     1, NULL),

    -- 系统设置
    (108, 10, '系统概览', '/System/Index',   'bi-info-circle',        1, 1, 'system:view',   1, NULL),

    -- 按钮权限
    (1001, 4, '处理报警', NULL, NULL, 1, 2, 'alarm:handle',   1, NULL),
    (1015, 3, '导出历史数据', NULL, NULL, 1, 2, 'data:export',   1, NULL),
    (1016, 4, '导出报警记录', NULL, NULL, 2, 2, 'alarm:export',  1, NULL),
    (1003, 6, '新增设备', NULL, NULL, 1, 2, 'device:add',     1, NULL),
    (1004, 6, '编辑设备', NULL, NULL, 2, 2, 'device:edit',    1, NULL),
    (1005, 6, '删除设备', NULL, NULL, 3, 2, 'device:delete',  1, NULL),
    (1006, 7, '新增型号', NULL, NULL, 1, 2, 'devicetype:add',    1, NULL),
    (1007, 7, '编辑型号', NULL, NULL, 2, 2, 'devicetype:edit',   1, NULL),
    (1008, 7, '删除型号', NULL, NULL, 3, 2, 'devicetype:delete', 1, NULL),
    (1009, 8, '新增类型', NULL, NULL, 1, 2, 'montype:add',    1, NULL),
    (1010, 8, '编辑类型', NULL, NULL, 2, 2, 'montype:edit',   1, NULL),
    (1011, 8, '删除类型', NULL, NULL, 3, 2, 'montype:delete', 1, NULL),
    (1012, 9, '新增区域', NULL, NULL, 1, 2, 'area:add',       1, NULL),
    (1013, 9, '编辑区域', NULL, NULL, 2, 2, 'area:edit',      1, NULL),
    (1014, 9, '删除区域', NULL, NULL, 3, 2, 'area:delete',    1, NULL),

    -- 系统设置下的二级菜单（Sort 从 2 起，「系统概览」占了首位）
    (101, 10, '用户管理', '/System/Users',      'bi-people',             2, 1, 'user:view',    1, NULL),    (102, 10, '角色权限', '/System/Roles',      'bi-shield-lock',        3, 1, 'role:view',    1, NULL),
    (103, 10, '菜单管理', '/System/Menus',      'bi-list-check',         4, 1, 'menu:view',    1, NULL),
    (104, 10, '企业信息', '/System/Company',    'bi-building',           5, 1, 'company:view', 1, NULL),
    (105, 10, '参数配置', '/System/Config',     'bi-sliders',            6, 1, 'config:view',  1, NULL),
    (106, 10, '登录日志', '/System/LoginLogs',  'bi-box-arrow-in-right', 7, 1, 'log:login',    1, NULL),
    (107, 10, '操作日志', '/System/OperLogs',   'bi-journal-text',       8, 1, 'log:oper',     1, NULL),

    -- 二级菜单下的按钮
    (2001, 101, '新增用户', NULL, NULL, 1, 2, 'user:add',    1, NULL),
    (2002, 101, '编辑用户', NULL, NULL, 2, 2, 'user:edit',   1, NULL),
    (2003, 101, '删除用户', NULL, NULL, 3, 2, 'user:delete', 1, NULL),
    (2004, 101, '重置密码', NULL, NULL, 4, 2, 'user:reset',  1, NULL),
    (2005, 102, '保存角色', NULL, NULL, 1, 2, 'role:save',   1, NULL),
    (2006, 102, '分配权限', NULL, NULL, 2, 2, 'role:grant',  1, NULL),
    (2007, 103, '保存菜单', NULL, NULL, 1, 2, 'menu:save',   1, NULL),
    (2008, 103, '删除菜单', NULL, NULL, 2, 2, 'menu:delete', 1, NULL),
    (2009, 104, '保存企业信息', NULL, NULL, 1, 2, 'company:save', 1, NULL),
    (2010, 105, '保存参数', NULL, NULL, 1, 2, 'config:save', 1, NULL),
    (2014, 2, '修改设备读数', NULL, NULL, 1, 2, 'data:edit', 1, '母账户可修改设备当前显示的读数，可在角色权限里授予其他角色');

/* ---------- 5. 角色授权 ----------
   超级管理员代码里直接放行，这里也全量插入，便于页面回显勾选状态。
   值班员：看数据 + 处理报警 + 导出。
   查看者：只读。                                                        */
-- 超级管理员：全部
INSERT IGNORE INTO SYS_Role_Menu (`RoleId`, `MenuId`)
    SELECT 1, Id FROM SYS_Menu;

    -- 值班员
INSERT IGNORE INTO SYS_Role_Menu (`RoleId`, `MenuId`)
    SELECT 2, Id FROM SYS_Menu
    WHERE Id IN (1, 2, 3, 4, 1001, 1015, 1016);

    -- 查看者
INSERT IGNORE INTO SYS_Role_Menu (`RoleId`, `MenuId`)
    SELECT 3, Id FROM SYS_Menu
    WHERE Id IN (1, 2, 3, 4);

/* ---------- 6. 监测类型字典 ----------
   这里是「监测类型可选择」的源头：现场需要哪些指标，就在这里维护。
   设备型号勾选这里的一部分，设备再勾选型号的一部分。
   本客户现场只做温湿度，故内置两项；需要粉尘/气体等指标时在「监测类型」页自行新增。 */
INSERT IGNORE INTO MON_Type (`Id`, `TypeCode`, `TypeName`, `Unit`, `DataType`, `DecimalDigits`, `DefaultMin`, `DefaultMax`, `Icon`, `Sort`, `Status`, `Remark`) VALUES
    (1, 'temp', '温度', '℃',   1, 1, -10, 50, 'bi-thermometer-half', 1, 1, '车间环境温度'),
    (2, 'humi', '湿度', '%RH',  1, 1,  20, 80, 'bi-droplet',          2, 1, '相对湿度');

/* ---------- 7. 区域 ---------- */
INSERT IGNORE INTO MON_Area (`Id`, `AreaName`, `AreaCode`, `Sort`, `Status`, `Remark`, `CreateTime`) VALUES
    (1, '一车间', 'A', 1, 1, '示例数据，可删除', NOW()),
    (2, '二车间', 'B', 2, 1, '示例数据，可删除', NOW());

/* ---------- 8. 设备型号 + 可测类型 ---------- */
INSERT IGNORE INTO MON_DeviceType (`Id`, `TypeName`, `Model`, `Brand`, `Status`, `Remark`, `CreateTime`) VALUES
    (1, '温湿度一体机', 'WSY-TH200', 'WSY', 1, '测温度和湿度两项', NOW());

    -- 型号 → 可测类型（第一层可选范围）
INSERT IGNORE INTO MON_DeviceType_Type (`DeviceTypeId`, `MonTypeId`, `Sort`) VALUES
    (1, 1, 1), (1, 2, 2);

/* ---------- 9. 设备 + 启用指标 ---------- */
INSERT IGNORE INTO MON_Device (`Id`, `DeviceNo`, `DeviceName`, `DeviceTypeId`, `AreaId`, `InstallAddress`, `Status`, `OnlineStatus`, `LastDataTime`, `InstallDate`, `CreateTime`, `Remark`) VALUES
    (1, '1', '一车间东侧温湿度', 1, 1, '一车间东侧立柱', 1, 1, NOW(), DATE_ADD(NOW(), INTERVAL -30 DAY), NOW(), '示例数据'),
    (2, '2', '二车间温湿度',     1, 2, '二车间中部',     1, 1, NOW(), DATE_ADD(NOW(), INTERVAL -30 DAY), NOW(), '示例数据');

    -- 设备 → 实际启用的指标 + 本设备阈值（第二层可选）
INSERT IGNORE INTO MON_Device_Type (`DeviceId`, `MonTypeId`, `MinValue`, `MaxValue`, `AlarmEnabled`, `Sort`) VALUES
    -- 设备1：湿度阈值收窄到 30~70，演示「同型号不同阈值」
    (1, 1, -10, 40, 1, 1),
    (1, 2,  30, 70, 1, 2),
    -- 设备2：用字典默认阈值
    (2, 1, -10, 50, 1, 1),
    (2, 2,  20, 80, 1, 2);

    -- 示例实时数据
INSERT IGNORE INTO MON_Data (`DeviceId`, `MonTypeId`, `Value`, `CollectTime`, `UpdateTime`) VALUES
    (1, 1, 24.5, NOW(), NOW()),
    (1, 2, 55.2, NOW(), NOW()),
    (2, 1, 26.8, NOW(), NOW()),
    (2, 2, 52.0, NOW(), NOW());

/* ---------- 10. 系统参数 ---------- */
INSERT IGNORE INTO SYS_Config (`ConfigKey`, `ConfigValue`, `Remark`, `UpdateTime`) VALUES
    ('Collect.OnlineThresholdSeconds', '120',  '超过这个秒数没收到数据就判定设备离线', NOW()),
    ('Collect.StatusCheckSeconds',     '15',   '在线状态巡检间隔（秒），越小掉线发现越快，范围 5~600', NOW()),
    ('Collect.SaveIntervalSeconds',    '0',    '历史数据入库间隔（秒），0=每条都存；1 秒一报建议设 5~10', NOW()),
    ('Collect.DataKeepDays',           '7',    'MON_Data 实时表保留天数', NOW()),
    ('Collect.HistoryKeepDays',        '365',  'MON_DataHistory 历史表保留天数', NOW()),
    ('Alarm.SuppressMinutes',          '10',   '同设备同指标在该分钟数内不重复报警', NOW()),
    ('Alarm.PushEnabled',              'false','报警推送总开关', NOW()),
    ('Mini.AppId',                     '',     '微信小程序 AppId', NOW()),
    ('Mini.AppSecret',                 '',     '微信小程序 AppSecret', NOW()),
    ('Mini.SubscribeTemplateId',       '',     '报警通知订阅消息模板 Id', NOW()),


/* ---------- 报警层级 ---------- */
INSERT IGNORE INTO SYS_AlertLevel (`Id`, `LevelName`, `SortOrder`, `EscalateMinutes`, `NotifySms`, `Enabled`, `Remark`, `CreateTime`)
VALUES
(1, '工作人员', 1, 20, 1, 1, '现场值班，最先收到报警，20 分钟未处理升级', NOW()),
(2, '管理层', 2, 20, 1, 1, '工作人员未处理时升级到此层，20 分钟未处理再升级', NOW()),
(3, '领导层', 3, 0, 1, 1, '最后一层，到顶不再升级', NOW());
