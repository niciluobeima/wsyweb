-- ============================================================
-- 表与字段注释（MySQL）
-- 作用：给所有表补中文注释、给所有字段补中文说明，便于交接与排障
-- 说明：幂等，可重复执行；只改注释，不动任何列定义
-- 执行时机：在 001_CreateTables_mysql.sql 之后
-- ============================================================
USE wsyweb;

ALTER TABLE `mon_area` COMMENT = '区域/车间字典（设备归属）';
ALTER TABLE `mon_type` COMMENT = '监测指标字典（温度/湿度/压差等，可增删）';
ALTER TABLE `mon_devicetype` COMMENT = '设备型号字典（品牌/型号/启停状态）';
ALTER TABLE `mon_devicetype_type` COMMENT = '型号可测指标关联（型号×指标，多对多）';
ALTER TABLE `mon_device` COMMENT = '设备档案（型号、区域、在线状态、上报周期）';
ALTER TABLE `mon_device_type` COMMENT = '单台设备启用的指标与阈值（设备×指标）';
ALTER TABLE `mon_data` COMMENT = '设备实时读数（每设备每指标一行，UPSERT 覆盖）';
ALTER TABLE `mon_datahistory` COMMENT = '历史数据（按节流间隔写入，默认保留 730 天）';
ALTER TABLE `mon_alarm` COMMENT = '报警记录（超限自动生成，含级别/处理状态/处理人）';
ALTER TABLE `mon_dataeditlog` COMMENT = '数据修改审计日志（人工改读数留痕）';
ALTER TABLE `mon_devicecommand` COMMENT = '下发指令队列（有效期、执行状态、设备回执）';
ALTER TABLE `mon_devicestatuslog` COMMENT = '设备在线状态变更记录（只在状态翻转时写一行）';
ALTER TABLE `mon_pushlog` COMMENT = '微信订阅消息推送记录（每次发送一行）';
ALTER TABLE `mon_subscriber` COMMENT = '用户微信订阅授权（OpenId 与剩余推送次数）';
ALTER TABLE `sys_alertlevel` COMMENT = '报警层级（推送分级用，当前未启用）';
ALTER TABLE `sys_company` COMMENT = '企业信息（名称、Logo、联系方式）';
ALTER TABLE `sys_config` COMMENT = '系统参数（键值对，采集/报警/小程序）';
ALTER TABLE `sys_loginlog` COMMENT = '登录日志';
ALTER TABLE `sys_operlog` COMMENT = '操作日志（谁在什么时候改了什么）';
ALTER TABLE `sys_menu` COMMENT = '菜单与按钮权限项';
ALTER TABLE `sys_role` COMMENT = '角色';
ALTER TABLE `sys_role_menu` COMMENT = '角色-菜单权限关联';
ALTER TABLE `sys_user` COMMENT = '用户账号（后台登录 + 小程序绑定）';
ALTER TABLE `sys_user_device` COMMENT = '用户负责的设备（小程序按此过滤可见范围）';
ALTER TABLE `sys_user_role` COMMENT = '用户-角色关联';

ALTER TABLE `mon_alarm`
  MODIFY COLUMN `Id` int NOT NULL AUTO_INCREMENT COMMENT '主键',
  MODIFY COLUMN `DeviceId` int NOT NULL COMMENT '设备 Id（MON_Device.Id）',
  MODIFY COLUMN `MonTypeId` int NOT NULL COMMENT '指标 Id（MON_Type.Id）',
  MODIFY COLUMN `AlarmValue` decimal(18,3) NOT NULL COMMENT '触发报警时的读数',
  MODIFY COLUMN `MinValue` decimal(18,3) DEFAULT NULL COMMENT '报警时的下限快照（空=不限）',
  MODIFY COLUMN `MaxValue` decimal(18,3) DEFAULT NULL COMMENT '报警时的上限快照（空=不限）',
  MODIFY COLUMN `AlarmLevel` int NOT NULL DEFAULT '2' COMMENT '报警级别：1提示 2警告 3严重',
  MODIFY COLUMN `AlarmContent` varchar(300) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '报警描述，如「温度 26.5 ℃ 高于上限 25.0 ℃」',
  MODIFY COLUMN `AlarmTime` datetime NOT NULL COMMENT '报警发生时间（取采集时间）',
  MODIFY COLUMN `Status` int NOT NULL DEFAULT '0' COMMENT '处理状态：0未处理 1已处理 2已忽略',
  MODIFY COLUMN `HandleUserId` int DEFAULT NULL COMMENT '处理人 Id（空=未处理）',
  MODIFY COLUMN `HandleUserName` varchar(50) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '处理人姓名（冗余存储，防改名后追不到人）',
  MODIFY COLUMN `HandleTime` datetime DEFAULT NULL COMMENT '处理时间',
  MODIFY COLUMN `HandleRemark` varchar(300) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '处理说明',
  MODIFY COLUMN `PushStatus` int NOT NULL DEFAULT '0' COMMENT '推送状态：0待推送 1推送成功 2推送失败 3本级无人',
  MODIFY COLUMN `NotifyLevelId` int DEFAULT NULL COMMENT '已通知到的报警层级 Id（升级推送用）',
  MODIFY COLUMN `NotifyTime` datetime DEFAULT NULL COMMENT '最近一次推送时间';

ALTER TABLE `mon_area`
  MODIFY COLUMN `Id` int NOT NULL AUTO_INCREMENT COMMENT '主键',
  MODIFY COLUMN `AreaName` varchar(50) COLLATE utf8mb4_general_ci NOT NULL COMMENT '区域名称（车间/楼层）',
  MODIFY COLUMN `AreaCode` varchar(30) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '区域编码',
  MODIFY COLUMN `Sort` int NOT NULL DEFAULT '0' COMMENT '显示排序（升序）',
  MODIFY COLUMN `Status` int NOT NULL DEFAULT '1' COMMENT '状态：1启用 0停用',
  MODIFY COLUMN `Remark` varchar(300) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '备注',
  MODIFY COLUMN `CreateTime` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP COMMENT '创建时间',
  MODIFY COLUMN `UpdateTime` datetime DEFAULT NULL COMMENT '更新时间',
  MODIFY COLUMN `CreateUserId` int DEFAULT NULL COMMENT '创建人 Id',
  MODIFY COLUMN `UpdateUserId` int DEFAULT NULL COMMENT '最后修改人 Id';

ALTER TABLE `mon_data`
  MODIFY COLUMN `Id` int NOT NULL AUTO_INCREMENT COMMENT '主键',
  MODIFY COLUMN `DeviceId` int NOT NULL COMMENT '设备 Id（MON_Device.Id）',
  MODIFY COLUMN `MonTypeId` int NOT NULL COMMENT '指标 Id（MON_Type.Id）',
  MODIFY COLUMN `Value` decimal(18,3) NOT NULL COMMENT '当前读数（已含补偿值）',
  MODIFY COLUMN `CollectTime` datetime NOT NULL COMMENT '本次读数的采集时间',
  MODIFY COLUMN `UpdateTime` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP COMMENT '最后写入时间（每次上报更新）',
  MODIFY COLUMN `IsManual` tinyint NOT NULL DEFAULT '0' COMMENT '是否为人工值：1是（仅在有效期内生效，到期自动让位实测）',
  MODIFY COLUMN `ManualTime` datetime DEFAULT NULL COMMENT '人工值写入时间',
  MODIFY COLUMN `ManualBy` varchar(50) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '人工值操作人';

ALTER TABLE `mon_dataeditlog`
  MODIFY COLUMN `Id` bigint NOT NULL AUTO_INCREMENT COMMENT '主键',
  MODIFY COLUMN `TableName` varchar(50) COLLATE utf8mb4_general_ci NOT NULL COMMENT '被修改的表名（MON_Data / MON_DataHistory）',
  MODIFY COLUMN `DeviceId` int NOT NULL COMMENT '设备 Id',
  MODIFY COLUMN `MonTypeId` int NOT NULL COMMENT '指标 Id',
  MODIFY COLUMN `CollectTime` datetime NOT NULL COMMENT '被修改那条记录的采集时间',
  MODIFY COLUMN `OldValue` decimal(18,3) DEFAULT NULL COMMENT '修改前的值',
  MODIFY COLUMN `NewValue` decimal(18,3) DEFAULT NULL COMMENT '修改后的值',
  MODIFY COLUMN `EditReason` varchar(200) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '修改原因',
  MODIFY COLUMN `OperatorId` int DEFAULT NULL COMMENT '操作人 Id',
  MODIFY COLUMN `OperatorName` varchar(50) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '操作人姓名',
  MODIFY COLUMN `OperatorIp` varchar(50) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '操作人 IP',
  MODIFY COLUMN `EditTime` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP COMMENT '修改时间';

ALTER TABLE `mon_datahistory`
  MODIFY COLUMN `Id` bigint NOT NULL AUTO_INCREMENT COMMENT '主键（自增）',
  MODIFY COLUMN `DeviceId` int NOT NULL COMMENT '设备 Id（MON_Device.Id）',
  MODIFY COLUMN `MonTypeId` int NOT NULL COMMENT '指标 Id（MON_Type.Id）',
  MODIFY COLUMN `Value` decimal(18,3) NOT NULL COMMENT '历史读数',
  MODIFY COLUMN `CollectTime` datetime NOT NULL COMMENT '采集时间（曲线 X 轴、按时间查询走这个字段的索引）',
  MODIFY COLUMN `CreateTime` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP COMMENT '入库时间';

ALTER TABLE `mon_device`
  MODIFY COLUMN `Id` int NOT NULL AUTO_INCREMENT COMMENT '主键',
  MODIFY COLUMN `DeviceNo` varchar(30) COLLATE utf8mb4_general_ci NOT NULL COMMENT '设备编号（与采集报文的 BN 对应，必须唯一）',
  MODIFY COLUMN `DeviceName` varchar(50) COLLATE utf8mb4_general_ci NOT NULL COMMENT '设备名称',
  MODIFY COLUMN `DeviceTypeId` int NOT NULL COMMENT '设备型号 Id（MON_DeviceType.Id）',
  MODIFY COLUMN `AreaId` int DEFAULT NULL COMMENT '所属区域 Id（MON_Area.Id）',
  MODIFY COLUMN `InstallAddress` varchar(200) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '安装位置描述',
  MODIFY COLUMN `Longitude` decimal(10,6) DEFAULT NULL COMMENT '经度',
  MODIFY COLUMN `Latitude` decimal(10,6) DEFAULT NULL COMMENT '纬度',
  MODIFY COLUMN `InstallDate` datetime DEFAULT NULL COMMENT '安装日期',
  MODIFY COLUMN `Status` int NOT NULL DEFAULT '1' COMMENT '状态：1启用 0停用（停用后上报的数据被忽略）',
  MODIFY COLUMN `OnlineStatus` int NOT NULL DEFAULT '0' COMMENT '在线状态：1在线 0离线（由定时任务按最后上报时间判定）',
  MODIFY COLUMN `LastDataTime` datetime DEFAULT NULL COMMENT '最后一次收到数据的时间',
  MODIFY COLUMN `Remark` varchar(300) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '备注',
  MODIFY COLUMN `CreateTime` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP COMMENT '创建时间',
  MODIFY COLUMN `UpdateTime` datetime DEFAULT NULL COMMENT '更新时间',
  MODIFY COLUMN `CreateUserId` int DEFAULT NULL COMMENT '创建人 Id',
  MODIFY COLUMN `UpdateUserId` int DEFAULT NULL COMMENT '最后修改人 Id',
  MODIFY COLUMN `UploadIntervalSeconds` int DEFAULT NULL COMMENT '设定上报周期（秒，人工填；实测周期为空时用它兜底人工值保持时长）',
  MODIFY COLUMN `MeasuredIntervalSeconds` int DEFAULT NULL COMMENT '实测上报周期（秒，服务端按到达间隔自动测算）';

ALTER TABLE `mon_device_type`
  MODIFY COLUMN `Id` int NOT NULL AUTO_INCREMENT COMMENT '主键',
  MODIFY COLUMN `DeviceId` int NOT NULL COMMENT '设备 Id（MON_Device.Id）',
  MODIFY COLUMN `MonTypeId` int NOT NULL COMMENT '指标 Id（MON_Type.Id）',
  MODIFY COLUMN `MinValue` decimal(18,3) DEFAULT NULL COMMENT '该设备此项指标的下限（空=不限）',
  MODIFY COLUMN `MaxValue` decimal(18,3) DEFAULT NULL COMMENT '该设备此项指标的上限（空=不限）',
  MODIFY COLUMN `AlarmEnabled` tinyint(1) NOT NULL DEFAULT '1' COMMENT '是否参与报警判定：1是 0否',
  MODIFY COLUMN `Sort` int NOT NULL DEFAULT '0' COMMENT '显示排序（决定卡片上指标的先后）',
  MODIFY COLUMN `OffsetValue` decimal(18,3) DEFAULT NULL COMMENT '读数补偿值（入库与报警判定前相加，用于校准偏差）';

ALTER TABLE `mon_devicecommand`
  MODIFY COLUMN `Id` bigint NOT NULL AUTO_INCREMENT COMMENT '主键',
  MODIFY COLUMN `DeviceId` int NOT NULL COMMENT '设备 Id',
  MODIFY COLUMN `DeviceNo` varchar(30) COLLATE utf8mb4_general_ci NOT NULL COMMENT '设备编号（冗余，便于设备上报时按箱号取指令）',
  MODIFY COLUMN `CommandType` varchar(20) COLLATE utf8mb4_general_ci NOT NULL DEFAULT 'setv' COMMENT '指令类型：setv=设定固定显示值 clear=恢复实测',
  MODIFY COLUMN `Payload` varchar(100) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '指令参数（setv 时形如「25.5|60.0」，按指标顺序用竖线分隔）',
  MODIFY COLUMN `TtlSeconds` int NOT NULL DEFAULT '300' COMMENT '有效期（秒），超时未执行自动作废',
  MODIFY COLUMN `Status` tinyint NOT NULL DEFAULT '0' COMMENT '状态：0待取走 1已下发 2已回执 3已作废',
  MODIFY COLUMN `Reason` varchar(200) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '下发原因',
  MODIFY COLUMN `OperatorId` int DEFAULT NULL COMMENT '操作人 Id',
  MODIFY COLUMN `OperatorName` varchar(50) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '操作人姓名',
  MODIFY COLUMN `CreateTime` datetime NOT NULL COMMENT '创建时间',
  MODIFY COLUMN `DispatchTime` datetime DEFAULT NULL COMMENT '被设备取走的时间',
  MODIFY COLUMN `AckTime` datetime DEFAULT NULL COMMENT '设备回执时间',
  MODIFY COLUMN `AckResult` varchar(100) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '设备回执内容或作废原因';

ALTER TABLE `mon_devicestatuslog`
  MODIFY COLUMN `Id` int NOT NULL AUTO_INCREMENT COMMENT '主键',
  MODIFY COLUMN `DeviceId` int NOT NULL COMMENT '设备 Id',
  MODIFY COLUMN `Status` tinyint NOT NULL COMMENT '变更后的状态：1在线 0离线',
  MODIFY COLUMN `ChangeTime` datetime NOT NULL COMMENT '状态变更时间';

ALTER TABLE `mon_devicetype`
  MODIFY COLUMN `Id` int NOT NULL AUTO_INCREMENT COMMENT '主键',
  MODIFY COLUMN `TypeName` varchar(50) COLLATE utf8mb4_general_ci NOT NULL COMMENT '型号名称',
  MODIFY COLUMN `Model` varchar(50) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '型号规格（如 TH-200）',
  MODIFY COLUMN `Brand` varchar(50) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '品牌/厂商',
  MODIFY COLUMN `Status` int NOT NULL DEFAULT '1' COMMENT '状态：1启用 0停用',
  MODIFY COLUMN `Remark` varchar(300) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '备注',
  MODIFY COLUMN `CreateTime` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP COMMENT '创建时间',
  MODIFY COLUMN `UpdateTime` datetime DEFAULT NULL COMMENT '更新时间',
  MODIFY COLUMN `CreateUserId` int DEFAULT NULL COMMENT '创建人 Id',
  MODIFY COLUMN `UpdateUserId` int DEFAULT NULL COMMENT '最后修改人 Id';

ALTER TABLE `mon_devicetype_type`
  MODIFY COLUMN `Id` int NOT NULL AUTO_INCREMENT COMMENT '主键',
  MODIFY COLUMN `DeviceTypeId` int NOT NULL COMMENT '型号 Id（MON_DeviceType.Id）',
  MODIFY COLUMN `MonTypeId` int NOT NULL COMMENT '该型号能测的指标 Id',
  MODIFY COLUMN `Sort` int NOT NULL DEFAULT '0' COMMENT '显示排序';

ALTER TABLE `mon_pushlog`
  MODIFY COLUMN `Id` int NOT NULL AUTO_INCREMENT COMMENT '主键',
  MODIFY COLUMN `AlarmId` int NOT NULL COMMENT '关联报警 Id',
  MODIFY COLUMN `UserId` int DEFAULT NULL COMMENT '接收人 Id',
  MODIFY COLUMN `OpenId` varchar(64) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '接收人微信 OpenId',
  MODIFY COLUMN `Channel` int NOT NULL DEFAULT '1' COMMENT '推送渠道：1微信订阅消息 2短信',
  MODIFY COLUMN `Status` int NOT NULL DEFAULT '0' COMMENT '发送结果：1成功 2失败',
  MODIFY COLUMN `Message` varchar(500) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '返回信息或失败原因（含层级名）',
  MODIFY COLUMN `CreateTime` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP COMMENT '发送时间';

ALTER TABLE `mon_subscriber`
  MODIFY COLUMN `Id` int NOT NULL AUTO_INCREMENT COMMENT '主键',
  MODIFY COLUMN `UserId` int NOT NULL COMMENT '用户 Id',
  MODIFY COLUMN `OpenId` varchar(64) COLLATE utf8mb4_general_ci NOT NULL COMMENT '用户微信 OpenId',
  MODIFY COLUMN `TemplateId` varchar(100) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '订阅消息模板 Id',
  MODIFY COLUMN `RemainCount` int NOT NULL DEFAULT '0' COMMENT '剩余可推送次数（用户每授权一次 +1）',
  MODIFY COLUMN `UpdateTime` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP COMMENT '更新时间';

ALTER TABLE `mon_type`
  MODIFY COLUMN `Id` int NOT NULL AUTO_INCREMENT COMMENT '主键',
  MODIFY COLUMN `TypeCode` varchar(30) COLLATE utf8mb4_general_ci NOT NULL COMMENT '指标编码（temp/humi/dpress；采集报文 DT 可直接用它）',
  MODIFY COLUMN `TypeName` varchar(50) COLLATE utf8mb4_general_ci NOT NULL COMMENT '指标名称（温度/湿度/压差）',
  MODIFY COLUMN `Unit` varchar(20) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '单位（℃ / %RH / Pa）',
  MODIFY COLUMN `DataType` int NOT NULL DEFAULT '1' COMMENT '数据类型：1数值 2开关量',
  MODIFY COLUMN `DecimalDigits` int NOT NULL DEFAULT '1' COMMENT '显示保留小数位',
  MODIFY COLUMN `DefaultMin` decimal(18,3) DEFAULT NULL COMMENT '默认下限（新增设备时带出，可改）',
  MODIFY COLUMN `DefaultMax` decimal(18,3) DEFAULT NULL COMMENT '默认上限（新增设备时带出，可改）',
  MODIFY COLUMN `Icon` varchar(50) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '图标类名',
  MODIFY COLUMN `Sort` int NOT NULL DEFAULT '0' COMMENT '显示排序',
  MODIFY COLUMN `Status` int NOT NULL DEFAULT '1' COMMENT '状态：1启用 0停用',
  MODIFY COLUMN `Remark` varchar(300) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '备注';

ALTER TABLE `sys_alertlevel`
  MODIFY COLUMN `Id` int NOT NULL AUTO_INCREMENT COMMENT '主键',
  MODIFY COLUMN `LevelName` varchar(50) COLLATE utf8mb4_general_ci NOT NULL COMMENT '层级名称（如：班组长 / 主管 / 厂长）',
  MODIFY COLUMN `SortOrder` int NOT NULL DEFAULT '1' COMMENT '层级顺序：0=不挂层级看全部设备；1=只看自己负责的设备；≥2 也看全部',
  MODIFY COLUMN `EscalateMinutes` int NOT NULL DEFAULT '0' COMMENT '多少分钟未处理升级到下一级（0=不升级）',
  MODIFY COLUMN `NotifySms` tinyint(1) NOT NULL DEFAULT '1' COMMENT '是否允许短信通知：1是 0否',
  MODIFY COLUMN `Enabled` tinyint(1) NOT NULL DEFAULT '1' COMMENT '是否启用：1是 0否',
  MODIFY COLUMN `Remark` varchar(200) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '备注',
  MODIFY COLUMN `CreateTime` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP COMMENT '创建时间',
  MODIFY COLUMN `UpdateTime` datetime DEFAULT NULL COMMENT '更新时间';

ALTER TABLE `sys_company`
  MODIFY COLUMN `Id` int NOT NULL AUTO_INCREMENT COMMENT '主键',
  MODIFY COLUMN `CompanyName` varchar(100) COLLATE utf8mb4_general_ci NOT NULL COMMENT '企业全称',
  MODIFY COLUMN `ShortName` varchar(50) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '企业简称',
  MODIFY COLUMN `Logo` varchar(200) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '企业 Logo 路径',
  MODIFY COLUMN `Contact` varchar(50) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '联系人',
  MODIFY COLUMN `Phone` varchar(30) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '联系电话',
  MODIFY COLUMN `Address` varchar(200) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '地址',
  MODIFY COLUMN `Remark` varchar(500) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '备注',
  MODIFY COLUMN `CreateTime` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP COMMENT '创建时间',
  MODIFY COLUMN `UpdateTime` datetime DEFAULT NULL COMMENT '更新时间',
  MODIFY COLUMN `CreateUserId` int DEFAULT NULL COMMENT '创建人 Id',
  MODIFY COLUMN `UpdateUserId` int DEFAULT NULL COMMENT '最后修改人 Id';

ALTER TABLE `sys_config`
  MODIFY COLUMN `Id` int NOT NULL AUTO_INCREMENT COMMENT '主键',
  MODIFY COLUMN `ConfigKey` varchar(100) COLLATE utf8mb4_general_ci NOT NULL COMMENT '参数键（如 Collect.OnlineThresholdSeconds）',
  MODIFY COLUMN `ConfigValue` varchar(2000) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '参数值',
  MODIFY COLUMN `Remark` varchar(200) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '说明',
  MODIFY COLUMN `UpdateTime` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP COMMENT '更新时间';

ALTER TABLE `sys_loginlog`
  MODIFY COLUMN `Id` int NOT NULL AUTO_INCREMENT COMMENT '主键',
  MODIFY COLUMN `UserId` int DEFAULT NULL COMMENT '用户 Id（登录失败时可能为空）',
  MODIFY COLUMN `UserName` varchar(50) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '登录账号',
  MODIFY COLUMN `LoginTime` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP COMMENT '登录时间',
  MODIFY COLUMN `Ip` varchar(50) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '客户端 IP',
  MODIFY COLUMN `UserAgent` varchar(300) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '浏览器标识',
  MODIFY COLUMN `IsSuccess` tinyint(1) NOT NULL DEFAULT '1' COMMENT '是否成功：1成功 0失败',
  MODIFY COLUMN `Message` varchar(200) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '失败原因';

ALTER TABLE `sys_menu`
  MODIFY COLUMN `Id` int NOT NULL AUTO_INCREMENT COMMENT '主键',
  MODIFY COLUMN `ParentId` int NOT NULL DEFAULT '0' COMMENT '父级 Id（0=顶级）',
  MODIFY COLUMN `MenuName` varchar(50) COLLATE utf8mb4_general_ci NOT NULL COMMENT '菜单或按钮名称',
  MODIFY COLUMN `Url` varchar(200) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '路由地址（按钮类型为空）',
  MODIFY COLUMN `Icon` varchar(50) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '图标类名',
  MODIFY COLUMN `Sort` int NOT NULL DEFAULT '0' COMMENT '同级排序',
  MODIFY COLUMN `MenuType` int NOT NULL DEFAULT '1' COMMENT '类型：1菜单 2按钮（按钮只做权限控制，不显示）',
  MODIFY COLUMN `PermissionCode` varchar(100) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '权限码（如 user:add），后端校验用',
  MODIFY COLUMN `Status` int NOT NULL DEFAULT '1' COMMENT '状态：1启用 0停用',
  MODIFY COLUMN `Remark` varchar(200) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '备注';

ALTER TABLE `sys_operlog`
  MODIFY COLUMN `Id` int NOT NULL AUTO_INCREMENT COMMENT '主键',
  MODIFY COLUMN `UserId` int DEFAULT NULL COMMENT '操作人 Id',
  MODIFY COLUMN `UserName` varchar(50) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '操作人账号',
  MODIFY COLUMN `Module` varchar(50) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '模块（如「用户管理」）',
  MODIFY COLUMN `Action` varchar(50) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '动作（新增/编辑/删除/导出）',
  MODIFY COLUMN `Content` varchar(1000) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '操作内容/对象',
  MODIFY COLUMN `Ip` varchar(50) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '客户端 IP',
  MODIFY COLUMN `CreateTime` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP COMMENT '操作时间';

ALTER TABLE `sys_role`
  MODIFY COLUMN `Id` int NOT NULL AUTO_INCREMENT COMMENT '主键',
  MODIFY COLUMN `RoleName` varchar(50) COLLATE utf8mb4_general_ci NOT NULL COMMENT '角色名称',
  MODIFY COLUMN `RoleCode` varchar(50) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '角色编码',
  MODIFY COLUMN `Sort` int NOT NULL DEFAULT '0' COMMENT '排序',
  MODIFY COLUMN `Status` int NOT NULL DEFAULT '1' COMMENT '状态：1启用 0停用',
  MODIFY COLUMN `Remark` varchar(500) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '备注',
  MODIFY COLUMN `CreateTime` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP COMMENT '创建时间',
  MODIFY COLUMN `UpdateTime` datetime DEFAULT NULL COMMENT '更新时间',
  MODIFY COLUMN `CreateUserId` int DEFAULT NULL COMMENT '创建人 Id',
  MODIFY COLUMN `UpdateUserId` int DEFAULT NULL COMMENT '最后修改人 Id';

ALTER TABLE `sys_role_menu`
  MODIFY COLUMN `Id` int NOT NULL AUTO_INCREMENT COMMENT '主键',
  MODIFY COLUMN `RoleId` int NOT NULL COMMENT '角色 Id',
  MODIFY COLUMN `MenuId` int NOT NULL COMMENT '菜单/按钮 Id';

ALTER TABLE `sys_user`
  MODIFY COLUMN `Id` int NOT NULL AUTO_INCREMENT COMMENT '主键',
  MODIFY COLUMN `UserName` varchar(50) COLLATE utf8mb4_general_ci NOT NULL COMMENT '登录账号（唯一；创建后不可修改）',
  MODIFY COLUMN `PasswordHash` varchar(64) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '密码哈希（SHA256 加盐后的大写十六进制）',
  MODIFY COLUMN `RealName` varchar(50) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '真实姓名',
  MODIFY COLUMN `Phone` varchar(20) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '手机号（小程序手机号登录的唯一凭据，不可重复）',
  MODIFY COLUMN `Email` varchar(100) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '邮箱',
  MODIFY COLUMN `OpenId` varchar(64) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '微信 OpenId（微信登录后绑定）',
  MODIFY COLUMN `Status` int NOT NULL DEFAULT '1' COMMENT '状态：1启用 0停用',
  MODIFY COLUMN `LastLoginTime` datetime DEFAULT NULL COMMENT '最后登录时间',
  MODIFY COLUMN `LastLoginIp` varchar(50) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '最后登录 IP',
  MODIFY COLUMN `Remark` varchar(500) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '备注',
  MODIFY COLUMN `CreateTime` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP COMMENT '创建时间',
  MODIFY COLUMN `UpdateTime` datetime DEFAULT NULL COMMENT '更新时间',
  MODIFY COLUMN `CreateUserId` int DEFAULT NULL COMMENT '创建人 Id',
  MODIFY COLUMN `UpdateUserId` int DEFAULT NULL COMMENT '最后修改人 Id',
  MODIFY COLUMN `AlertLevelId` int DEFAULT NULL COMMENT '报警层级 Id（决定可见设备范围与接收哪一级推送）',
  MODIFY COLUMN `AllowWebLogin` tinyint NOT NULL DEFAULT '1' COMMENT '是否允许登录后台：1允许 0仅小程序',
  MODIFY COLUMN `BindCode` varchar(12) COLLATE utf8mb4_general_ci DEFAULT NULL COMMENT '小程序绑定码（6 位，一次性）',
  MODIFY COLUMN `BindCodeExpire` datetime DEFAULT NULL COMMENT '绑定码过期时间';

ALTER TABLE `sys_user_device`
  MODIFY COLUMN `Id` int NOT NULL AUTO_INCREMENT COMMENT '主键',
  MODIFY COLUMN `UserId` int NOT NULL COMMENT '用户 Id',
  MODIFY COLUMN `DeviceId` int NOT NULL COMMENT '该用户负责的设备 Id',
  MODIFY COLUMN `CreateTime` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP COMMENT '创建时间';

ALTER TABLE `sys_user_role`
  MODIFY COLUMN `Id` int NOT NULL AUTO_INCREMENT COMMENT '主键',
  MODIFY COLUMN `UserId` int NOT NULL COMMENT '用户 Id',
  MODIFY COLUMN `RoleId` int NOT NULL COMMENT '角色 Id';
