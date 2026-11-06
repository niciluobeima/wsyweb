/* =============================================================
   迁移脚本：新增「在线状态巡检间隔」参数
   适用：已建库的环境（新建库直接跑 002 即可）
   说明：可重复执行（幂等）
   背景：巡检间隔原先写死在 DeviceStatusWorker 里（60 秒），
         传感器 1 秒一报时掉线要等 1 分钟才显示；
         改成可配置后按现场上报频率调整，改完不用重启服务。
   ============================================================= */

USE [WsyDb];
GO

IF NOT EXISTS (SELECT 1 FROM SYS_Config WHERE ConfigKey = 'Collect.StatusCheckSeconds')
BEGIN
    INSERT INTO SYS_Config (ConfigKey, ConfigValue, Remark, UpdateTime)
    VALUES ('Collect.StatusCheckSeconds', '15',
            N'在线状态巡检间隔（秒），越小掉线发现越快，范围 5~600', GETDATE());

    PRINT '已新增参数 Collect.StatusCheckSeconds = 15';
END
ELSE
BEGIN
    PRINT '参数 Collect.StatusCheckSeconds 已存在，跳过';
END
GO

PRINT '迁移完成：重启 WsyMonitorJob 后新巡检间隔生效。';
GO
