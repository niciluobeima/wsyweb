/* =============================================================
   工厂环境监测系统 —— 建库建表脚本
   数据库：WsyDb
   执行方式：SSMS 打开本文件，直接 F5（可重复执行，不会重复建表）
   说明：本系统的 EF 层关闭了自动迁移，表结构以此脚本为准。
   ============================================================= */

IF DB_ID('WsyDb') IS NULL
BEGIN
    CREATE DATABASE [WsyDb];
END
GO

USE [WsyDb];
GO

/* =============================================================
   一、系统域：企业 / 用户 / 角色 / 菜单 / 日志 / 配置
   ============================================================= */

-- 企业信息（单租户，只存一条）
IF OBJECT_ID('SYS_Company', 'U') IS NULL
BEGIN
    CREATE TABLE SYS_Company
    (
        Id            INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        CompanyName   NVARCHAR(100) NOT NULL,
        ShortName     NVARCHAR(50)  NULL,
        Logo          NVARCHAR(200) NULL,
        Contact       NVARCHAR(50)  NULL,
        Phone         NVARCHAR(30)  NULL,
        Address       NVARCHAR(200) NULL,
        Remark        NVARCHAR(500) NULL,
        CreateTime    DATETIME      NOT NULL DEFAULT(GETDATE()),
        UpdateTime    DATETIME      NULL,
        CreateUserId  INT           NULL,
        UpdateUserId  INT           NULL
    );
END
GO

-- 用户
IF OBJECT_ID('SYS_User', 'U') IS NULL
BEGIN
    CREATE TABLE SYS_User
    (
        Id             INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        UserName       NVARCHAR(50)  NOT NULL,
        PasswordHash   NVARCHAR(64)  NOT NULL,
        RealName       NVARCHAR(50)  NULL,
        Phone          NVARCHAR(20)  NULL,
        Email          NVARCHAR(100) NULL,
        OpenId         NVARCHAR(64)  NULL,
        Status         INT           NOT NULL DEFAULT(1),
        LastLoginTime  DATETIME      NULL,
        LastLoginIp    NVARCHAR(50)  NULL,
        Remark         NVARCHAR(500) NULL,
        CreateTime     DATETIME      NOT NULL DEFAULT(GETDATE()),
        UpdateTime     DATETIME      NULL,
        CreateUserId   INT           NULL,
        UpdateUserId   INT           NULL,
        CONSTRAINT UQ_SYS_User_UserName UNIQUE (UserName)
    );

    CREATE INDEX IX_SYS_User_OpenId ON SYS_User(OpenId);
END
GO

-- 角色
IF OBJECT_ID('SYS_Role', 'U') IS NULL
BEGIN
    CREATE TABLE SYS_Role
    (
        Id          INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        RoleName    NVARCHAR(50)  NOT NULL,
        RoleCode    NVARCHAR(50)  NULL,
        Sort        INT           NOT NULL DEFAULT(0),
        Status      INT           NOT NULL DEFAULT(1),
        Remark      NVARCHAR(500) NULL,
        CreateTime  DATETIME      NOT NULL DEFAULT(GETDATE()),
        UpdateTime  DATETIME      NULL,
        CreateUserId INT          NULL,
        UpdateUserId INT          NULL
    );
END
GO

-- 用户-角色
IF OBJECT_ID('SYS_User_Role', 'U') IS NULL
BEGIN
    CREATE TABLE SYS_User_Role
    (
        Id     INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        UserId INT NOT NULL,
        RoleId INT NOT NULL
    );

    CREATE UNIQUE INDEX UQ_SYS_User_Role ON SYS_User_Role(UserId, RoleId);
END
GO

-- 菜单 / 按钮权限（同一棵树，MenuType 区分）
IF OBJECT_ID('SYS_Menu', 'U') IS NULL
BEGIN
    CREATE TABLE SYS_Menu
    (
        Id             INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        ParentId       INT           NOT NULL DEFAULT(0),
        MenuName       NVARCHAR(50)  NOT NULL,
        Url            NVARCHAR(200) NULL,
        Icon           NVARCHAR(50)  NULL,
        Sort           INT           NOT NULL DEFAULT(0),
        MenuType       INT           NOT NULL DEFAULT(1),
        PermissionCode NVARCHAR(100) NULL,
        Status         INT           NOT NULL DEFAULT(1),
        Remark         NVARCHAR(200) NULL
    );

    CREATE INDEX IX_SYS_Menu_Parent ON SYS_Menu(ParentId, Sort);
END
GO

-- 角色-菜单
IF OBJECT_ID('SYS_Role_Menu', 'U') IS NULL
BEGIN
    CREATE TABLE SYS_Role_Menu
    (
        Id     INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        RoleId INT NOT NULL,
        MenuId INT NOT NULL
    );

    CREATE UNIQUE INDEX UQ_SYS_Role_Menu ON SYS_Role_Menu(RoleId, MenuId);
END
GO

-- 登录日志
IF OBJECT_ID('SYS_LoginLog', 'U') IS NULL
BEGIN
    CREATE TABLE SYS_LoginLog
    (
        Id        INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        UserId    INT           NULL,
        UserName  NVARCHAR(50)  NULL,
        LoginTime DATETIME      NOT NULL DEFAULT(GETDATE()),
        Ip        NVARCHAR(50)  NULL,
        UserAgent NVARCHAR(300) NULL,
        IsSuccess BIT           NOT NULL DEFAULT(1),
        Message   NVARCHAR(200) NULL
    );

    CREATE INDEX IX_SYS_LoginLog_Time ON SYS_LoginLog(LoginTime DESC);
END
GO

-- 操作日志
IF OBJECT_ID('SYS_OperLog', 'U') IS NULL
BEGIN
    CREATE TABLE SYS_OperLog
    (
        Id         INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        UserId     INT            NULL,
        UserName   NVARCHAR(50)   NULL,
        Module     NVARCHAR(50)   NULL,
        Action     NVARCHAR(50)   NULL,
        Content    NVARCHAR(1000) NULL,
        Ip         NVARCHAR(50)   NULL,
        CreateTime DATETIME       NOT NULL DEFAULT(GETDATE())
    );

    CREATE INDEX IX_SYS_OperLog_Time ON SYS_OperLog(CreateTime DESC);
END
GO

-- 系统参数
IF OBJECT_ID('SYS_Config', 'U') IS NULL
BEGIN
    CREATE TABLE SYS_Config
    (
        Id          INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        ConfigKey   NVARCHAR(100)  NOT NULL,
        ConfigValue NVARCHAR(2000) NULL,
        Remark      NVARCHAR(200)  NULL,
        UpdateTime  DATETIME       NOT NULL DEFAULT(GETDATE()),
        CONSTRAINT UQ_SYS_Config_Key UNIQUE (ConfigKey)
    );
END
GO


/* =============================================================
   二、监测域：类型字典 / 区域 / 型号 / 设备 / 数据 / 报警
   ============================================================= */

-- 监测类型字典（「监测类型可选」的根）
IF OBJECT_ID('MON_Type', 'U') IS NULL
BEGIN
    CREATE TABLE MON_Type
    (
        Id            INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        TypeCode      NVARCHAR(30)  NOT NULL,
        TypeName      NVARCHAR(50)  NOT NULL,
        Unit          NVARCHAR(20)  NULL,
        DataType      INT           NOT NULL DEFAULT(1),
        DecimalDigits INT           NOT NULL DEFAULT(1),
        DefaultMin    DECIMAL(18,3) NULL,
        DefaultMax    DECIMAL(18,3) NULL,
        Icon          NVARCHAR(50)  NULL,
        Sort          INT           NOT NULL DEFAULT(0),
        Status        INT           NOT NULL DEFAULT(1),
        Remark        NVARCHAR(300) NULL,
        CONSTRAINT UQ_MON_Type_Code UNIQUE (TypeCode)
    );
END
GO

-- 区域 / 车间
IF OBJECT_ID('MON_Area', 'U') IS NULL
BEGIN
    CREATE TABLE MON_Area
    (
        Id          INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        AreaName    NVARCHAR(50)  NOT NULL,
        AreaCode    NVARCHAR(30)  NULL,
        Sort        INT           NOT NULL DEFAULT(0),
        Status      INT           NOT NULL DEFAULT(1),
        Remark      NVARCHAR(300) NULL,
        CreateTime  DATETIME      NOT NULL DEFAULT(GETDATE()),
        UpdateTime  DATETIME      NULL,
        CreateUserId INT          NULL,
        UpdateUserId INT          NULL
    );
END
GO

-- 设备型号
IF OBJECT_ID('MON_DeviceType', 'U') IS NULL
BEGIN
    CREATE TABLE MON_DeviceType
    (
        Id          INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        TypeName    NVARCHAR(50)  NOT NULL,
        Model       NVARCHAR(50)  NULL,
        Brand       NVARCHAR(50)  NULL,
        Status      INT           NOT NULL DEFAULT(1),
        Remark      NVARCHAR(300) NULL,
        CreateTime  DATETIME      NOT NULL DEFAULT(GETDATE()),
        UpdateTime  DATETIME      NULL,
        CreateUserId INT          NULL,
        UpdateUserId INT          NULL
    );
END
GO

-- 型号可支持的监测类型（第一层可选范围）
IF OBJECT_ID('MON_DeviceType_Type', 'U') IS NULL
BEGIN
    CREATE TABLE MON_DeviceType_Type
    (
        Id           INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        DeviceTypeId INT NOT NULL,
        MonTypeId    INT NOT NULL,
        Sort         INT NOT NULL DEFAULT(0)
    );

    CREATE UNIQUE INDEX UQ_MON_DeviceType_Type ON MON_DeviceType_Type(DeviceTypeId, MonTypeId);
END
GO

-- 设备（DeviceNo 就是传感器上报的箱号 BN）
IF OBJECT_ID('MON_Device', 'U') IS NULL
BEGIN
    CREATE TABLE MON_Device
    (
        Id             INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        DeviceNo       NVARCHAR(30)  NOT NULL,
        DeviceName     NVARCHAR(50)  NOT NULL,
        DeviceTypeId   INT           NOT NULL,
        AreaId         INT           NULL,
        InstallAddress NVARCHAR(200) NULL,
        Longitude      DECIMAL(10,6) NULL,
        Latitude       DECIMAL(10,6) NULL,
        InstallDate    DATETIME      NULL,
        Status         INT           NOT NULL DEFAULT(1),
        OnlineStatus   INT           NOT NULL DEFAULT(0),
        LastDataTime   DATETIME      NULL,
        Remark         NVARCHAR(300) NULL,
        CreateTime     DATETIME      NOT NULL DEFAULT(GETDATE()),
        UpdateTime     DATETIME      NULL,
        CreateUserId   INT           NULL,
        UpdateUserId   INT           NULL,
        CONSTRAINT UQ_MON_Device_No UNIQUE (DeviceNo)
    );

    CREATE INDEX IX_MON_Device_Area ON MON_Device(AreaId);
    CREATE INDEX IX_MON_Device_Type ON MON_Device(DeviceTypeId);
END
GO

-- 设备实际启用的指标 + 专属阈值（第二层可选 + 报警依据）
IF OBJECT_ID('MON_Device_Type', 'U') IS NULL
BEGIN
    CREATE TABLE MON_Device_Type
    (
        Id           INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        DeviceId     INT           NOT NULL,
        MonTypeId    INT           NOT NULL,
        MinValue     DECIMAL(18,3) NULL,
        MaxValue     DECIMAL(18,3) NULL,
        AlarmEnabled BIT           NOT NULL DEFAULT(1),
        Sort         INT           NOT NULL DEFAULT(0)
    );

    CREATE UNIQUE INDEX UQ_MON_Device_Type ON MON_Device_Type(DeviceId, MonTypeId);
END
GO

-- 实时数据（每设备每指标一条最新值）
IF OBJECT_ID('MON_Data', 'U') IS NULL
BEGIN
    CREATE TABLE MON_Data
    (
        Id          INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        DeviceId    INT           NOT NULL,
        MonTypeId   INT           NOT NULL,
        Value       DECIMAL(18,3) NOT NULL,
        CollectTime DATETIME      NOT NULL,
        UpdateTime  DATETIME      NOT NULL DEFAULT(GETDATE())
    );

    -- 这条唯一索引是「实时表只有最新一条」的保证，采集接口靠它做 UPSERT
    CREATE UNIQUE INDEX UQ_MON_Data_Device_Type ON MON_Data(DeviceId, MonTypeId);
END
GO

-- 历史数据（数据量最大，Id 用 BIGINT）
IF OBJECT_ID('MON_DataHistory', 'U') IS NULL
BEGIN
    CREATE TABLE MON_DataHistory
    (
        Id          BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        DeviceId    INT           NOT NULL,
        MonTypeId   INT           NOT NULL,
        Value       DECIMAL(18,3) NOT NULL,
        CollectTime DATETIME      NOT NULL,
        CreateTime  DATETIME      NOT NULL DEFAULT(GETDATE())
    );

    -- 按设备+指标+时间查历史曲线；按时间清理旧数据
    CREATE INDEX IX_MON_DataHistory_Query ON MON_DataHistory(DeviceId, MonTypeId, CollectTime DESC);
    CREATE INDEX IX_MON_DataHistory_Time  ON MON_DataHistory(CollectTime);
END
GO

-- 报警记录
IF OBJECT_ID('MON_Alarm', 'U') IS NULL
BEGIN
    CREATE TABLE MON_Alarm
    (
        Id            INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        DeviceId      INT           NOT NULL,
        MonTypeId     INT           NOT NULL,
        AlarmValue    DECIMAL(18,3) NOT NULL,
        MinValue      DECIMAL(18,3) NULL,
        MaxValue      DECIMAL(18,3) NULL,
        AlarmLevel    INT           NOT NULL DEFAULT(2),
        AlarmContent  NVARCHAR(300) NULL,
        AlarmTime     DATETIME      NOT NULL,
        Status        INT           NOT NULL DEFAULT(0),
        HandleUserId  INT           NULL,
        HandleUserName NVARCHAR(50) NULL,
        HandleTime    DATETIME      NULL,
        HandleRemark  NVARCHAR(300) NULL,
        PushStatus    INT           NOT NULL DEFAULT(0)
    );

    -- 未处理报警列表 + 时间范围查询
    CREATE INDEX IX_MON_Alarm_Status ON MON_Alarm(Status, AlarmTime DESC);
    CREATE INDEX IX_MON_Alarm_Device ON MON_Alarm(DeviceId, AlarmTime DESC);
    CREATE INDEX IX_MON_Alarm_Push   ON MON_Alarm(PushStatus, AlarmTime);
END
GO

-- 推送日志
IF OBJECT_ID('MON_PushLog', 'U') IS NULL
BEGIN
    CREATE TABLE MON_PushLog
    (
        Id         INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        AlarmId    INT           NOT NULL,
        UserId     INT           NULL,
        OpenId     NVARCHAR(64)  NULL,
        Channel    INT           NOT NULL DEFAULT(1),
        Status     INT           NOT NULL DEFAULT(0),
        Message    NVARCHAR(500) NULL,
        CreateTime DATETIME      NOT NULL DEFAULT(GETDATE())
    );

    CREATE INDEX IX_MON_PushLog_Alarm ON MON_PushLog(AlarmId);
END
GO

-- 小程序订阅消息余量
IF OBJECT_ID('MON_Subscriber', 'U') IS NULL
BEGIN
    CREATE TABLE MON_Subscriber
    (
        Id          INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        UserId      INT           NOT NULL,
        OpenId      NVARCHAR(64)  NOT NULL,
        TemplateId  NVARCHAR(100) NULL,
        RemainCount INT           NOT NULL DEFAULT(0),
        UpdateTime  DATETIME      NOT NULL DEFAULT(GETDATE())
    );

    CREATE UNIQUE INDEX UQ_MON_Subscriber ON MON_Subscriber(UserId, OpenId, TemplateId);
END
GO

PRINT '建表完成：WsyDb';
GO
