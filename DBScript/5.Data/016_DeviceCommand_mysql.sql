/* =============================================================
   迁移脚本：新增「设备指令」表（MON_DeviceCommand）

   为什么需要这张表：
     设备和服务器之间原本只有「设备 → 服务器」的上行链路，
     服务器没有任何办法把东西送到设备上。所以后台想改设备屏幕上的显示值，
     必须先有一个"信箱"——后台把指令写进来，设备下次上报时顺手取走。

   用法（三条接口见 docs/设备指令对接说明.md）：
     1. 后台「设备管理 → 下发显示值」写一条指令，Status=0（待取走）
     2. 设备上报时调 GET /api/BoxData/cmd?bn=1 取走 → Status=1，记 DispatchTime
     3. 设备执行完调 POST /api/BoxData/ack 回执 → Status=2
     4. 超过 CreateTime + TtlSeconds 还没执行 → Status=3（已过期）

   说明：可重复执行（幂等）
   ============================================================= */

USE `wsyweb`;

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

/* 顺手把历史遗留的过期指令标掉，避免老库里堆积"永远待取"的记录（可重复执行） */
UPDATE `MON_DeviceCommand`
SET `Status` = 3
WHERE `Status` = 0
  AND DATE_ADD(`CreateTime`, INTERVAL `TtlSeconds` SECOND) < NOW();

SELECT '迁移完成：MON_DeviceCommand 表已就绪' AS result;
