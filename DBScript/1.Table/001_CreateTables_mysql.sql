/* =============================================================
   工厂环境监测系统 —— MySQL 版建库建表脚本（由 T-SQL 版自动转换）
   数据库：wsyweb
   执行：mysql -u root -p < 001_CreateTables_mysql.sql
   说明：只建结构，数据见 5.Data 目录
   ============================================================= */

/* =============================================================
   工厂环境监测系统 —— 建库建表脚本
   数据库：wsyweb
   执行方式：SSMS 打开本文件，直接 F5（可重复执行，不会重复建表）
   说明：本系统的 EF 层关闭了自动迁移，表结构以此脚本为准。
   ============================================================= */

CREATE DATABASE IF NOT EXISTS `wsyweb` DEFAULT CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci;

USE `wsyweb`;

/* =============================================================
   一、系统域：企业 / 用户 / 角色 / 菜单 / 日志 / 配置
   ============================================================= */

-- 企业信息（单租户，只存一条）
CREATE TABLE IF NOT EXISTS `SYS_Company`
    (
        `Id`            INT AUTO_INCREMENT NOT NULL PRIMARY KEY,
        `CompanyName`   VARCHAR(100) NOT NULL,
        `ShortName`     VARCHAR(50)  NULL,
        `Logo`          VARCHAR(200) NULL,
        `Contact`       VARCHAR(50)  NULL,
        `Phone`         VARCHAR(30)  NULL,
        `Address`       VARCHAR(200) NULL,
        `Remark`        VARCHAR(500) NULL,
        `CreateTime`    DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
        `UpdateTime`    DATETIME      NULL,
        `CreateUserId`  INT           NULL,
        `UpdateUserId`  INT           NULL
    );

-- 用户
CREATE TABLE IF NOT EXISTS `SYS_User`
    (
        `Id`             INT AUTO_INCREMENT NOT NULL PRIMARY KEY,
        `UserName`       VARCHAR(50)  NOT NULL,
        -- 允许为空：一线人员只在小程序里用手机号登录，不需要后台密码
        `PasswordHash`   VARCHAR(64)  NULL,
        `RealName`       VARCHAR(50)  NULL,
        `Phone`          VARCHAR(20)  NULL,
        `Email`          VARCHAR(100) NULL,
        `OpenId`         VARCHAR(64)  NULL,
        `Status`         INT           NOT NULL DEFAULT 1,
        `LastLoginTime`  DATETIME      NULL,
        `LastLoginIp`    VARCHAR(50)  NULL,
        `Remark`         VARCHAR(500) NULL,
        `CreateTime`     DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
        `UpdateTime`     DATETIME      NULL,
        `CreateUserId`   INT           NULL,
        `UpdateUserId`   INT           NULL,
        `AlertLevelId` INT           NULL,
        -- 0 = 只能进小程序，登不了 Web 后台（一线人员）
        `AllowWebLogin` TINYINT      NOT NULL DEFAULT 1,
        CONSTRAINT UQ_SYS_User_UserName UNIQUE (UserName),
        KEY `IX_SYS_User_OpenId` (`OpenId`),
        KEY `IX_SYS_User_Phone` (`Phone`)
    );

    

-- 角色
CREATE TABLE IF NOT EXISTS `SYS_Role`
    (
        `Id`          INT AUTO_INCREMENT NOT NULL PRIMARY KEY,
        `RoleName`    VARCHAR(50)  NOT NULL,
        `RoleCode`    VARCHAR(50)  NULL,
        `Sort`        INT           NOT NULL DEFAULT 0,
        `Status`      INT           NOT NULL DEFAULT 1,
        `Remark`      VARCHAR(500) NULL,
        `CreateTime`  DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
        `UpdateTime`  DATETIME      NULL,
        `CreateUserId` INT          NULL,
        `UpdateUserId` INT          NULL
    );

-- 用户-角色
CREATE TABLE IF NOT EXISTS `SYS_User_Role`
    (
        `Id`     INT AUTO_INCREMENT NOT NULL PRIMARY KEY,
        `UserId` INT NOT NULL,
        `RoleId` INT NOT NULL,
        UNIQUE KEY `UQ_SYS_User_Role` (`UserId`, `RoleId`)
    );

-- 用户负责的设备（小程序里 L1 工作人员只能看这些设备）
CREATE TABLE IF NOT EXISTS `SYS_User_Device`
    (
        `Id`         INT AUTO_INCREMENT NOT NULL PRIMARY KEY,
        `UserId`     INT      NOT NULL,
        `DeviceId`   INT      NOT NULL,
        `CreateTime` DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
        UNIQUE KEY `UQ_User_Device` (`UserId`, `DeviceId`),
        KEY `IX_User_Device_Device` (`DeviceId`)
    ) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4
      COMMENT = '用户负责的设备（小程序按此过滤可见范围）';

    

-- 菜单 / 按钮权限（同一棵树，MenuType 区分）
CREATE TABLE IF NOT EXISTS `SYS_Menu`
    (
        `Id`             INT AUTO_INCREMENT NOT NULL PRIMARY KEY,
        `ParentId`       INT           NOT NULL DEFAULT 0,
        `MenuName`       VARCHAR(50)  NOT NULL,
        `Url`            VARCHAR(200) NULL,
        `Icon`           VARCHAR(50)  NULL,
        `Sort`           INT           NOT NULL DEFAULT 0,
        `MenuType`       INT           NOT NULL DEFAULT 1,
        `PermissionCode` VARCHAR(100) NULL,
        `Status`         INT           NOT NULL DEFAULT 1,
        `Remark`         VARCHAR(200) NULL,
        KEY `IX_SYS_Menu_Parent` (`ParentId`, `Sort`)
    );

    

-- 角色-菜单
CREATE TABLE IF NOT EXISTS `SYS_Role_Menu`
    (
        `Id`     INT AUTO_INCREMENT NOT NULL PRIMARY KEY,
        `RoleId` INT NOT NULL,
        `MenuId` INT NOT NULL,
        UNIQUE KEY `UQ_SYS_Role_Menu` (`RoleId`, `MenuId`)
    );

    

-- 登录日志
CREATE TABLE IF NOT EXISTS `SYS_LoginLog`
    (
        `Id`        INT AUTO_INCREMENT NOT NULL PRIMARY KEY,
        `UserId`    INT           NULL,
        `UserName`  VARCHAR(50)  NULL,
        `LoginTime` DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
        `Ip`        VARCHAR(50)  NULL,
        `UserAgent` VARCHAR(300) NULL,
        `IsSuccess` TINYINT(1)           NOT NULL DEFAULT 1,
        `Message`   VARCHAR(200) NULL,
        KEY `IX_SYS_LoginLog_Time` (`LoginTime` DESC)
    );

    

-- 操作日志
CREATE TABLE IF NOT EXISTS `SYS_OperLog`
    (
        `Id`         INT AUTO_INCREMENT NOT NULL PRIMARY KEY,
        `UserId`     INT            NULL,
        `UserName`   VARCHAR(50)   NULL,
        `Module`     VARCHAR(50)   NULL,
        `Action`     VARCHAR(50)   NULL,
        `Content`    VARCHAR(1000) NULL,
        `Ip`         VARCHAR(50)   NULL,
        `CreateTime` DATETIME       NOT NULL DEFAULT CURRENT_TIMESTAMP,
        KEY `IX_SYS_OperLog_Time` (`CreateTime` DESC)
    );

    

-- 系统参数
CREATE TABLE IF NOT EXISTS `SYS_Config`
    (
        `Id`          INT AUTO_INCREMENT NOT NULL PRIMARY KEY,
        `ConfigKey`   VARCHAR(100)  NOT NULL,
        `ConfigValue` VARCHAR(2000) NULL,
        `Remark`      VARCHAR(200)  NULL,
        `UpdateTime`  DATETIME       NOT NULL DEFAULT CURRENT_TIMESTAMP,
        CONSTRAINT UQ_SYS_Config_Key UNIQUE (ConfigKey)
    );

/* =============================================================
   二、监测域：类型字典 / 区域 / 型号 / 设备 / 数据 / 报警
   ============================================================= */

-- 监测类型字典（「监测类型可选」的根）
CREATE TABLE IF NOT EXISTS `MON_Type`
    (
        `Id`            INT AUTO_INCREMENT NOT NULL PRIMARY KEY,
        `TypeCode`      VARCHAR(30)  NOT NULL,
        `TypeName`      VARCHAR(50)  NOT NULL,
        `Unit`          VARCHAR(20)  NULL,
        `DataType`      INT           NOT NULL DEFAULT 1,
        `DecimalDigits` INT           NOT NULL DEFAULT 1,
        `DefaultMin`    DECIMAL(18,3) NULL,
        `DefaultMax`    DECIMAL(18,3) NULL,
        `Icon`          VARCHAR(50)  NULL,
        `Sort`          INT           NOT NULL DEFAULT 0,
        `Status`        INT           NOT NULL DEFAULT 1,
        `Remark`        VARCHAR(300) NULL,
        CONSTRAINT UQ_MON_Type_Code UNIQUE (TypeCode)
    );

-- 区域 / 车间
CREATE TABLE IF NOT EXISTS `MON_Area`
    (
        `Id`          INT AUTO_INCREMENT NOT NULL PRIMARY KEY,
        `AreaName`    VARCHAR(50)  NOT NULL,
        `AreaCode`    VARCHAR(30)  NULL,
        `Sort`        INT           NOT NULL DEFAULT 0,
        `Status`      INT           NOT NULL DEFAULT 1,
        `Remark`      VARCHAR(300) NULL,
        `CreateTime`  DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
        `UpdateTime`  DATETIME      NULL,
        `CreateUserId` INT          NULL,
        `UpdateUserId` INT          NULL
    );

-- 设备型号
CREATE TABLE IF NOT EXISTS `MON_DeviceType`
    (
        `Id`          INT AUTO_INCREMENT NOT NULL PRIMARY KEY,
        `TypeName`    VARCHAR(50)  NOT NULL,
        `Model`       VARCHAR(50)  NULL,
        `Brand`       VARCHAR(50)  NULL,
        `Status`      INT           NOT NULL DEFAULT 1,
        `Remark`      VARCHAR(300) NULL,
        `CreateTime`  DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
        `UpdateTime`  DATETIME      NULL,
        `CreateUserId` INT          NULL,
        `UpdateUserId` INT          NULL
    );

-- 型号可支持的监测类型（第一层可选范围）
CREATE TABLE IF NOT EXISTS `MON_DeviceType_Type`
    (
        `Id`           INT AUTO_INCREMENT NOT NULL PRIMARY KEY,
        `DeviceTypeId` INT NOT NULL,
        `MonTypeId`    INT NOT NULL,
        `Sort`         INT NOT NULL DEFAULT 0,
        UNIQUE KEY `UQ_MON_DeviceType_Type` (`DeviceTypeId`, `MonTypeId`)
    );

    

-- 设备（DeviceNo 就是传感器上报的箱号 BN）
CREATE TABLE IF NOT EXISTS `MON_Device`
    (
        `Id`             INT AUTO_INCREMENT NOT NULL PRIMARY KEY,
        `DeviceNo`       VARCHAR(30)  NOT NULL,
        `DeviceName`     VARCHAR(50)  NOT NULL,
        `DeviceTypeId`   INT           NOT NULL,
        `AreaId`         INT           NULL,
        `InstallAddress` VARCHAR(200) NULL,
        `Longitude`      DECIMAL(10,6) NULL,
        `Latitude`       DECIMAL(10,6) NULL,
        `InstallDate`    DATETIME      NULL,
        `Status`         INT           NOT NULL DEFAULT 1,
        `OnlineStatus`   INT           NOT NULL DEFAULT 0,
        `LastDataTime`   DATETIME      NULL,
        `Remark`         VARCHAR(300) NULL,
        `CreateTime`     DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
        `UpdateTime`     DATETIME      NULL,
        `CreateUserId`   INT           NULL,
        `UpdateUserId`   INT           NULL,
        `UploadIntervalSeconds` INT   NULL,
        -- 软件设定的上报周期 vs 采集服务自动测算的实测周期，两者不一致说明下发没生效
        `MeasuredIntervalSeconds` INT NULL,
        CONSTRAINT UQ_MON_Device_No UNIQUE (DeviceNo),
        KEY `IX_MON_Device_Area` (`AreaId`),
        KEY `IX_MON_Device_Type` (`DeviceTypeId`)
    );

    
    

-- 设备实际启用的指标 + 专属阈值（第二层可选 + 报警依据）
CREATE TABLE IF NOT EXISTS `MON_Device_Type`
    (
        `Id`           INT AUTO_INCREMENT NOT NULL PRIMARY KEY,
        `DeviceId`     INT           NOT NULL,
        `MonTypeId`    INT           NOT NULL,
        `MinValue`     DECIMAL(18,3) NULL,
        `MaxValue`     DECIMAL(18,3) NULL,
        `AlarmEnabled` TINYINT(1)           NOT NULL DEFAULT 1,
        `OffsetValue`  DECIMAL(18,3) NULL,
        `Sort`         INT           NOT NULL DEFAULT 0,
        UNIQUE KEY `UQ_MON_Device_Type` (`DeviceId`, `MonTypeId`)
    );

    

-- 实时数据（每设备每指标一条最新值）
CREATE TABLE IF NOT EXISTS `MON_Data`
    (
        `Id`          INT AUTO_INCREMENT NOT NULL PRIMARY KEY,
        `DeviceId`    INT           NOT NULL,
        `MonTypeId`   INT           NOT NULL,
        `Value`       DECIMAL(18,3) NOT NULL,
        `CollectTime` DATETIME      NOT NULL,
        `UpdateTime`  DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
        -- 人工锁定：1 时传感器上报不再覆盖 Value，页面显示这行人工值，可一键恢复实测
        `IsManual`    TINYINT       NOT NULL DEFAULT 0,
        `ManualTime`  DATETIME      NULL,
        `ManualBy`    VARCHAR(50)   NULL,
        UNIQUE KEY `UQ_MON_Data_Device_Type` (`DeviceId`, `MonTypeId`)
    );

    -- 这条唯一索引是「实时表只有最新一条」的保证，采集接口靠它做 UPSERT
    

-- 历史数据（数据量最大，Id 用 BIGINT）
CREATE TABLE IF NOT EXISTS `MON_DataHistory`
    (
        `Id`          BIGINT AUTO_INCREMENT NOT NULL PRIMARY KEY,
        `DeviceId`    INT           NOT NULL,
        `MonTypeId`   INT           NOT NULL,
        `Value`       DECIMAL(18,3) NOT NULL,
        `CollectTime` DATETIME      NOT NULL,
        `CreateTime`  DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
        KEY `IX_MON_DataHistory_Query` (`DeviceId`, `MonTypeId`, `CollectTime` DESC),
        KEY `IX_MON_DataHistory_Time` (`CollectTime`)
    );

    -- 按设备+指标+时间查历史曲线；按时间清理旧数据
    
    

-- 报警记录
CREATE TABLE IF NOT EXISTS `MON_Alarm`
    (
        `Id`            INT AUTO_INCREMENT NOT NULL PRIMARY KEY,
        `DeviceId`      INT           NOT NULL,
        `MonTypeId`     INT           NOT NULL,
        `AlarmValue`    DECIMAL(18,3) NOT NULL,
        `MinValue`      DECIMAL(18,3) NULL,
        `MaxValue`      DECIMAL(18,3) NULL,
        `AlarmLevel`    INT           NOT NULL DEFAULT 2,
        `AlarmContent`  VARCHAR(300) NULL,
        `AlarmTime`     DATETIME      NOT NULL,
        `Status`        INT           NOT NULL DEFAULT 0,
        `HandleUserId`  INT           NULL,
        `HandleUserName` VARCHAR(50) NULL,
        `HandleTime`    DATETIME      NULL,
        `HandleRemark`  VARCHAR(300) NULL,
        `PushStatus`    INT           NOT NULL DEFAULT 0,
        -- 逐级升级推送：推到哪一级了、本级什么时候推的（升级间隔从这里算）
        `NotifyLevelId` INT           NULL,
        `NotifyTime`    DATETIME      NULL,
        KEY `IX_MON_Alarm_Status` (`Status`, `AlarmTime` DESC),
        KEY `IX_MON_Alarm_Device` (`DeviceId`, `AlarmTime` DESC),
        KEY `IX_MON_Alarm_Push` (`PushStatus`, `AlarmTime`)
    );

    -- 未处理报警列表 + 时间范围查询
    
    
    

-- 推送日志
CREATE TABLE IF NOT EXISTS `MON_PushLog`
    (
        `Id`         INT AUTO_INCREMENT NOT NULL PRIMARY KEY,
        `AlarmId`    INT           NOT NULL,
        `UserId`     INT           NULL,
        `OpenId`     VARCHAR(64)  NULL,
        `Channel`    INT           NOT NULL DEFAULT 1,
        `Status`     INT           NOT NULL DEFAULT 0,
        `Message`    VARCHAR(500) NULL,
        `CreateTime` DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
        KEY `IX_MON_PushLog_Alarm` (`AlarmId`)
    );

    

-- 小程序订阅消息余量
CREATE TABLE IF NOT EXISTS `MON_Subscriber`
    (
        `Id`          INT AUTO_INCREMENT NOT NULL PRIMARY KEY,
        `UserId`      INT           NOT NULL,
        `OpenId`      VARCHAR(64)  NOT NULL,
        `TemplateId`  VARCHAR(100) NULL,
        `RemainCount` INT           NOT NULL DEFAULT 0,
        `UpdateTime`  DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
        UNIQUE KEY `UQ_MON_Subscriber` (`UserId`, `OpenId`, `TemplateId`)
    );

/* ---------- 报警层级（后加） ---------- */
CREATE TABLE IF NOT EXISTS `SYS_AlertLevel`
    (
        `Id`               INT AUTO_INCREMENT NOT NULL PRIMARY KEY,
        `LevelName`        VARCHAR(50)  NOT NULL,
        `SortOrder`        INT           NOT NULL DEFAULT 1,
        `EscalateMinutes`  INT           NOT NULL DEFAULT 0,
        `NotifySms`        TINYINT(1)           NOT NULL DEFAULT 1,
        `Enabled`          TINYINT(1)           NOT NULL DEFAULT 1,
        `Remark`           VARCHAR(200) NULL,
        `CreateTime`       DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
        `UpdateTime`       DATETIME      NULL
    );

/* ---------- 数据修改审计日志（后加） ---------- */
-- 设备在线状态变更记录（只在状态翻转时写一行，供「在线记录」页面统计）
CREATE TABLE IF NOT EXISTS `MON_DeviceStatusLog`
    (
        `Id`         INT      AUTO_INCREMENT NOT NULL PRIMARY KEY,
        `DeviceId`   INT      NOT NULL,
        `Status`     TINYINT  NOT NULL COMMENT '1 上线 / 0 离线',
        `ChangeTime` DATETIME NOT NULL COMMENT '状态变化时间',
        KEY `IX_StatusLog_Device` (`DeviceId`, `ChangeTime`),
        KEY `IX_StatusLog_Time` (`ChangeTime`)
    );

/* 下发给设备的指令：后台写一条，设备下次上报时取走执行。
   用途是临时改掉设备屏幕上的显示值（原来只有上行链路，服务器无法反向通知设备）。 */
CREATE TABLE IF NOT EXISTS `MON_DeviceCommand`
    (
        `Id`            BIGINT AUTO_INCREMENT NOT NULL PRIMARY KEY,
        `DeviceId`      INT          NOT NULL,
        `DeviceNo`      VARCHAR(30)  NOT NULL COMMENT '设备编号，对应上报报文的 BN',
        `CommandType`   VARCHAR(20)  NOT NULL DEFAULT 'setv' COMMENT 'setv 固定显示值 / clear 恢复实测',
        `Payload`       VARCHAR(100) NULL COMMENT '原样下发的内容，setv 格式为「温度|湿度」',
        `TtlSeconds`    INT          NOT NULL DEFAULT 300 COMMENT '有效秒数，到期失效',
        `Status`        TINYINT      NOT NULL DEFAULT 0 COMMENT '0 待取走 / 1 已下发 / 2 已回执 / 3 已过期 / 4 已取消',
        `Reason`        VARCHAR(200) NULL COMMENT '下发原因，必填',
        `OperatorId`    INT          NULL,
        `OperatorName`  VARCHAR(50)  NULL,
        `CreateTime`    DATETIME     NOT NULL,
        `DispatchTime`  DATETIME     NULL COMMENT '设备取走的时间',
        `AckTime`       DATETIME     NULL COMMENT '设备回执时间',
        `AckResult`     VARCHAR(100) NULL COMMENT '设备回执内容',
        KEY `IX_DeviceCommand_Device` (`DeviceId`, `Status`, `CreateTime`),
        KEY `IX_DeviceCommand_No` (`DeviceNo`, `Status`)
    );

CREATE TABLE IF NOT EXISTS `MON_DataEditLog`
    (
        `Id`            BIGINT AUTO_INCREMENT NOT NULL PRIMARY KEY,
        `TableName`     VARCHAR(50)  NOT NULL,
        `DeviceId`      INT           NOT NULL,
        `MonTypeId`     INT           NOT NULL,
        `CollectTime`   DATETIME      NOT NULL,
        `OldValue`      DECIMAL(18,3) NULL,
        `NewValue`      DECIMAL(18,3) NULL,
        `EditReason`    VARCHAR(200) NULL,
        `OperatorId`    INT           NULL,
        `OperatorName`  VARCHAR(50)  NULL,
        `OperatorIp`    VARCHAR(50)  NULL,
        `EditTime`      DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
        KEY `IX_MON_DataEditLog_Device` (`DeviceId`, `MonTypeId`, `CollectTime` DESC)
    );

