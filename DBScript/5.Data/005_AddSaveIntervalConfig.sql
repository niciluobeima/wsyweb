/* =============================================================
   迁移脚本：新增「历史数据入库间隔」参数（入库抽稀）
   适用：已建库的环境（新建库直接跑 002 即可）
   说明：可重复执行（幂等）
   背景：传感器 1 秒一报时，历史表按秒增长，30 台设备一天约 518 万行。
         该参数允许按固定间隔只落一条历史，实时显示与报警判定不受影响。
         触发报警的那一条无论间隔到没到都会补写，保证报警值在曲线上能找到。
   ============================================================= */

USE [WsyDb];
GO

IF NOT EXISTS (SELECT 1 FROM SYS_Config WHERE ConfigKey = 'Collect.SaveIntervalSeconds')
BEGIN
    INSERT INTO SYS_Config (ConfigKey, ConfigValue, Remark, UpdateTime)
    VALUES ('Collect.SaveIntervalSeconds', '0',
            N'历史数据入库间隔（秒），0=每条都存；1 秒一报建议设 5~10', GETDATE());

    PRINT '已新增参数 Collect.SaveIntervalSeconds = 0（不抽稀）';
END
ELSE
BEGIN
    PRINT '参数 Collect.SaveIntervalSeconds 已存在，跳过';
END
GO

PRINT '迁移完成：改完参数最多 30 秒生效，无需重启 WsyCollectorApi。';
GO
