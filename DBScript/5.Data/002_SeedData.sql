/* =============================================================
   初始化数据脚本
   内容：企业信息、角色、admin 账号、菜单权限树、监测类型字典、
         示例区域/型号/设备/指标/实时数据、系统参数
   说明：可重复执行，已有数据时整段跳过。
   默认账号：admin / admin123（首次登录后请立刻修改）
   ============================================================= */

USE [WsyDb];
GO

/* ---------- 1. 企业信息 ---------- */
IF NOT EXISTS (SELECT 1 FROM SYS_Company)
BEGIN
    INSERT INTO SYS_Company (CompanyName, ShortName, Logo, Contact, Phone, Address, Remark, CreateTime)
    VALUES (N'XX 工厂环境监测系统', N'环境监测', N'/Content/images/logo.png',
            N'管理员', N'', N'', N'请在「系统设置 - 企业信息」中修改为实际信息', GETDATE());
END
GO

/* ---------- 2. 角色 ---------- */
IF NOT EXISTS (SELECT 1 FROM SYS_Role)
BEGIN
    SET IDENTITY_INSERT SYS_Role ON;

    INSERT INTO SYS_Role (Id, RoleName, RoleCode, Sort, Status, Remark, CreateTime) VALUES
    (1, N'超级管理员', 'Admin',    1, 1, N'拥有全部权限，不受菜单授权限制', GETDATE()),
    (2, N'值班员',     'Operator', 2, 1, N'可查看数据、处理报警、导出数据', GETDATE()),
    (3, N'查看者',     'Viewer',   3, 1, N'只读，不能修改任何数据', GETDATE());

    SET IDENTITY_INSERT SYS_Role OFF;
END
GO

/* ---------- 3. 用户 ---------- */
IF NOT EXISTS (SELECT 1 FROM SYS_User)
BEGIN
    /* admin123 的 SHA256（盐：Wsy@2026#EnvMon） */
    INSERT INTO SYS_User (UserName, PasswordHash, RealName, Phone, Status, CreateTime, Remark)
    VALUES ('admin', '92E96694592117328FDD627BD4D18FEC32F70932AF244625CCF4AA7205D19778',
            N'系统管理员', '', 1, GETDATE(), N'内置超级管理员，请及时修改默认密码');
END
GO

IF NOT EXISTS (SELECT 1 FROM SYS_User_Role)
BEGIN
    INSERT INTO SYS_User_Role (UserId, RoleId)
    SELECT u.Id, 1 FROM SYS_User u WHERE u.UserName = 'admin';
END
GO

/* ---------- 4. 菜单 / 按钮权限树 ----------
   MenuType：1=菜单（左侧可见）  2=按钮（页面用 PermissionCode 判断）
   Id 规则：主菜单 1~99，二级菜单 101~，按钮 1001~                    */
IF NOT EXISTS (SELECT 1 FROM SYS_Menu)
BEGIN
    SET IDENTITY_INSERT SYS_Menu ON;

    INSERT INTO SYS_Menu (Id, ParentId, MenuName, Url, Icon, Sort, MenuType, PermissionCode, Status, Remark) VALUES
    -- 一级菜单
    (1,  0, N'首页概览', '/Home/Index',        'bi-speedometer2',        1, 1, 'home:view',     1, NULL),
    (2,  0, N'实时数据', '/Data/Realtime',     'bi-broadcast',           2, 1, 'data:realtime', 1, NULL),
    (3,  0, N'历史数据', '/Data/History',      'bi-graph-up',            3, 1, 'data:history',  1, NULL),
    (4,  0, N'报警管理', '/Alarm/Index',       'bi-bell',                4, 1, 'alarm:view',    1, NULL),
    (6,  0, N'设备管理', '/Device/Index',      'bi-cpu',                 6, 1, 'device:view',   1, NULL),
    (7,  0, N'设备型号', '/DeviceType/Index',  'bi-hdd-network',         7, 1, 'devicetype:view', 1, NULL),
    (8,  0, N'监测类型', '/MonType/Index',     'bi-thermometer-half',    8, 1, 'montype:view',  1, NULL),
    (9,  0, N'区域管理', '/Area/Index',        'bi-diagram-3',           9, 1, 'area:view',     1, NULL),
    (10, 0, N'系统设置', '/System/Index',      'bi-gear',               10, 1, 'system:view',   1, NULL),

    -- 按钮权限
    (1001, 4, N'处理报警', NULL, NULL, 1, 2, 'alarm:handle',   1, NULL),
    (1015, 3, N'导出历史数据', NULL, NULL, 1, 2, 'data:export',   1, NULL),
    (1016, 4, N'导出报警记录', NULL, NULL, 2, 2, 'alarm:export',  1, NULL),
    (1003, 6, N'新增设备', NULL, NULL, 1, 2, 'device:add',     1, NULL),
    (1004, 6, N'编辑设备', NULL, NULL, 2, 2, 'device:edit',    1, NULL),
    (1005, 6, N'删除设备', NULL, NULL, 3, 2, 'device:delete',  1, NULL),
    (1006, 7, N'新增型号', NULL, NULL, 1, 2, 'devicetype:add',    1, NULL),
    (1007, 7, N'编辑型号', NULL, NULL, 2, 2, 'devicetype:edit',   1, NULL),
    (1008, 7, N'删除型号', NULL, NULL, 3, 2, 'devicetype:delete', 1, NULL),
    (1009, 8, N'新增类型', NULL, NULL, 1, 2, 'montype:add',    1, NULL),
    (1010, 8, N'编辑类型', NULL, NULL, 2, 2, 'montype:edit',   1, NULL),
    (1011, 8, N'删除类型', NULL, NULL, 3, 2, 'montype:delete', 1, NULL),
    (1012, 9, N'新增区域', NULL, NULL, 1, 2, 'area:add',       1, NULL),
    (1013, 9, N'编辑区域', NULL, NULL, 2, 2, 'area:edit',      1, NULL),
    (1014, 9, N'删除区域', NULL, NULL, 3, 2, 'area:delete',    1, NULL),

    -- 系统设置下的二级菜单
    (101, 10, N'用户管理', '/System/Users',      'bi-people',             1, 1, 'user:view',    1, NULL),
    (102, 10, N'角色权限', '/System/Roles',      'bi-shield-lock',        2, 1, 'role:view',    1, NULL),
    (103, 10, N'菜单管理', '/System/Menus',      'bi-list-check',         3, 1, 'menu:view',    1, NULL),
    (104, 10, N'企业信息', '/System/Company',    'bi-building',           4, 1, 'company:view', 1, NULL),
    (105, 10, N'参数配置', '/System/Config',     'bi-sliders',            5, 1, 'config:view',  1, NULL),
    (106, 10, N'登录日志', '/System/LoginLogs',  'bi-box-arrow-in-right', 6, 1, 'log:login',    1, NULL),
    (107, 10, N'操作日志', '/System/OperLogs',   'bi-journal-text',       7, 1, 'log:oper',     1, NULL),

    -- 二级菜单下的按钮
    (2001, 101, N'新增用户', NULL, NULL, 1, 2, 'user:add',    1, NULL),
    (2002, 101, N'编辑用户', NULL, NULL, 2, 2, 'user:edit',   1, NULL),
    (2003, 101, N'删除用户', NULL, NULL, 3, 2, 'user:delete', 1, NULL),
    (2004, 101, N'重置密码', NULL, NULL, 4, 2, 'user:reset',  1, NULL),
    (2005, 102, N'保存角色', NULL, NULL, 1, 2, 'role:save',   1, NULL),
    (2006, 102, N'分配权限', NULL, NULL, 2, 2, 'role:grant',  1, NULL),
    (2007, 103, N'保存菜单', NULL, NULL, 1, 2, 'menu:save',   1, NULL),
    (2008, 103, N'删除菜单', NULL, NULL, 2, 2, 'menu:delete', 1, NULL),
    (2009, 104, N'保存企业信息', NULL, NULL, 1, 2, 'company:save', 1, NULL),
    (2010, 105, N'保存参数', NULL, NULL, 1, 2, 'config:save', 1, NULL);

    SET IDENTITY_INSERT SYS_Menu OFF;
END
GO

/* ---------- 5. 角色授权 ----------
   超级管理员代码里直接放行，这里也全量插入，便于页面回显勾选状态。
   值班员：看数据 + 处理报警 + 导出。
   查看者：只读。                                                        */
IF NOT EXISTS (SELECT 1 FROM SYS_Role_Menu)
BEGIN
    -- 超级管理员：全部
    INSERT INTO SYS_Role_Menu (RoleId, MenuId)
    SELECT 1, Id FROM SYS_Menu;

    -- 值班员
    INSERT INTO SYS_Role_Menu (RoleId, MenuId)
    SELECT 2, Id FROM SYS_Menu
    WHERE Id IN (1, 2, 3, 4, 1001, 1015, 1016);

    -- 查看者
    INSERT INTO SYS_Role_Menu (RoleId, MenuId)
    SELECT 3, Id FROM SYS_Menu
    WHERE Id IN (1, 2, 3, 4);
END
GO

/* ---------- 6. 监测类型字典 ----------
   这里是「监测类型可选择」的源头：现场需要哪些指标，就在这里维护。
   设备型号勾选这里的一部分，设备再勾选型号的一部分。
   本客户现场只做温湿度，故内置两项；需要粉尘/气体等指标时在「监测类型」页自行新增。 */
IF NOT EXISTS (SELECT 1 FROM MON_Type)
BEGIN
    SET IDENTITY_INSERT MON_Type ON;

    INSERT INTO MON_Type (Id, TypeCode, TypeName, Unit, DataType, DecimalDigits, DefaultMin, DefaultMax, Icon, Sort, Status, Remark) VALUES
    (1, 'temp', N'温度', N'℃',   1, 1, -10, 50, 'bi-thermometer-half', 1, 1, N'车间环境温度'),
    (2, 'humi', N'湿度', N'%RH',  1, 1,  20, 80, 'bi-droplet',          2, 1, N'相对湿度');

    SET IDENTITY_INSERT MON_Type OFF;
END
GO

/* ---------- 7. 区域 ---------- */
IF NOT EXISTS (SELECT 1 FROM MON_Area)
BEGIN
    SET IDENTITY_INSERT MON_Area ON;

    INSERT INTO MON_Area (Id, AreaName, AreaCode, Sort, Status, Remark, CreateTime) VALUES
    (1, N'一车间', 'A', 1, 1, N'示例数据，可删除', GETDATE()),
    (2, N'二车间', 'B', 2, 1, N'示例数据，可删除', GETDATE());

    SET IDENTITY_INSERT MON_Area OFF;
END
GO

/* ---------- 8. 设备型号 + 可测类型 ---------- */
IF NOT EXISTS (SELECT 1 FROM MON_DeviceType)
BEGIN
    SET IDENTITY_INSERT MON_DeviceType ON;

    INSERT INTO MON_DeviceType (Id, TypeName, Model, Brand, Status, Remark, CreateTime) VALUES
    (1, N'温湿度一体机', 'WSY-TH200', N'WSY', 1, N'测温度和湿度两项', GETDATE());

    SET IDENTITY_INSERT MON_DeviceType OFF;

    -- 型号 → 可测类型（第一层可选范围）
    INSERT INTO MON_DeviceType_Type (DeviceTypeId, MonTypeId, Sort) VALUES
    (1, 1, 1), (1, 2, 2);
END
GO

/* ---------- 9. 设备 + 启用指标 ---------- */
IF NOT EXISTS (SELECT 1 FROM MON_Device)
BEGIN
    SET IDENTITY_INSERT MON_Device ON;

    INSERT INTO MON_Device (Id, DeviceNo, DeviceName, DeviceTypeId, AreaId, InstallAddress, Status, OnlineStatus, LastDataTime, InstallDate, CreateTime, Remark) VALUES
    (1, '1', N'一车间东侧温湿度', 1, 1, N'一车间东侧立柱', 1, 1, GETDATE(), DATEADD(DAY,-30,GETDATE()), GETDATE(), N'示例数据'),
    (2, '2', N'二车间温湿度',     1, 2, N'二车间中部',     1, 1, GETDATE(), DATEADD(DAY,-30,GETDATE()), GETDATE(), N'示例数据');

    SET IDENTITY_INSERT MON_Device OFF;

    -- 设备 → 实际启用的指标 + 本设备阈值（第二层可选）
    INSERT INTO MON_Device_Type (DeviceId, MonTypeId, MinValue, MaxValue, AlarmEnabled, Sort) VALUES
    -- 设备1：湿度阈值收窄到 30~70，演示「同型号不同阈值」
    (1, 1, -10, 40, 1, 1),
    (1, 2,  30, 70, 1, 2),
    -- 设备2：用字典默认阈值
    (2, 1, -10, 50, 1, 1),
    (2, 2,  20, 80, 1, 2);

    -- 示例实时数据
    INSERT INTO MON_Data (DeviceId, MonTypeId, Value, CollectTime, UpdateTime) VALUES
    (1, 1, 24.5, GETDATE(), GETDATE()),
    (1, 2, 55.2, GETDATE(), GETDATE()),
    (2, 1, 26.8, GETDATE(), GETDATE()),
    (2, 2, 52.0, GETDATE(), GETDATE());
END
GO

/* ---------- 10. 系统参数 ---------- */
IF NOT EXISTS (SELECT 1 FROM SYS_Config)
BEGIN
    INSERT INTO SYS_Config (ConfigKey, ConfigValue, Remark, UpdateTime) VALUES
    ('Collect.OnlineThresholdSeconds', '120',  N'超过这个秒数没收到数据就判定设备离线', GETDATE()),
    ('Collect.StatusCheckSeconds',     '15',   N'在线状态巡检间隔（秒），越小掉线发现越快，范围 5~600', GETDATE()),
    ('Collect.SaveIntervalSeconds',    '0',    N'历史数据入库间隔（秒），0=每条都存；1 秒一报建议设 5~10', GETDATE()),
    ('Collect.DataKeepDays',           '7',    N'MON_Data 实时表保留天数', GETDATE()),
    ('Collect.HistoryKeepDays',        '365',  N'MON_DataHistory 历史表保留天数', GETDATE()),
    ('Alarm.SuppressMinutes',          '10',   N'同设备同指标在该分钟数内不重复报警', GETDATE()),
    ('Alarm.PushEnabled',              'false',N'报警推送总开关', GETDATE()),
    ('Mini.AppId',                     '',     N'微信小程序 AppId', GETDATE()),
    ('Mini.AppSecret',                 '',     N'微信小程序 AppSecret', GETDATE()),
    ('Mini.SubscribeTemplateId',       '',     N'报警通知订阅消息模板 Id', GETDATE()),
    ('Push.WeComWebhook',              '',     N'企业微信群机器人 Webhook（可选备用通道）', GETDATE());
END
GO

PRINT '初始化数据完成。默认账号：admin / admin123';
GO
