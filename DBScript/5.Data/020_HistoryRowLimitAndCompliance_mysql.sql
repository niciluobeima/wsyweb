/* =============================================================
   迁移脚本：历史数据行数上限 + 达标率统计
   适用：已建库的环境（新建库跑完 001 + 002 + 011 + 012 + 013 后再跑本脚本）
   说明：可重复执行（幂等）

   一、历史表行数上限（替代原先只有「按天数删」的单一策略）
     MON_DataHistory 是增长最快的表，按天数保留有个问题：
     设备上报频率一变，实际保留的数据量就跟着变，磁盘和查询压力无法预估。
     这里增加按行数裁剪：每设备每指标只保留最新 N 行，多出来的从最旧开始删。
       Collect.HistoryMaxRowsPerMetric  默认 1000000（100 万行/设备指标）
     换算：N 行 ÷（86400 ÷ 上报周期秒）= 保留天数
       100 万行：1 秒一报 ≈ 11.6 天；6 秒一报 ≈ 69 天；60 秒一报 ≈ 694 天
     原来的 Collect.HistoryKeepDays 保留，作为「陈旧数据兜底」，两个条件都生效。

   二、达标率统计
     吸收自 PZProject，但避开它的三处问题：
       · PZ 分日/月/年三张表 → 这里单表 + PeriodType；
       · PZ 只判上限（Value < UpperLimit），低于下限算合格 → 这里用双限；
       · PZ 设备白名单硬编码在代码里 → 这里按指标阈值是否存在动态判定。
     保留期：Collect.ComplianceKeepDays，默认 3650 天（10 年）。

   注意：本脚本不修改现场已有的 Collect.HistoryKeepDays / DataKeepDays 值。
   ============================================================= */

USE `wsyweb`;

/* ---------- 1. 达标率表（单表 + 周期类型） ---------- */

CREATE TABLE IF NOT EXISTS `MON_ComplianceRate`
    (
        `Id`          BIGINT AUTO_INCREMENT NOT NULL PRIMARY KEY,
        `DeviceId`    INT           NOT NULL,
        `MonTypeId`   INT           NOT NULL,
        -- 1 日 / 2 月 / 3 年
        `PeriodType`  TINYINT       NOT NULL,
        -- 日 2026-11-13 / 月 2026-11 / 年 2026（字符串存，跨年跨月查询不必做日期运算）
        `PeriodKey`   VARCHAR(10)   NOT NULL,
        -- 参与统计的原始条数（阈值两侧都为空时不计入，所以不等于该周期全部条数）
        `TotalCount`  INT           NOT NULL DEFAULT 0,
        -- 达标条数：MinValue <= Value <= MaxValue；只有单侧阈值时只判该侧
        `OkCount`     INT           NOT NULL DEFAULT 0,
        `UpdateTime`  DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
        UNIQUE KEY `UQ_MON_ComplianceRate` (`DeviceId`, `MonTypeId`, `PeriodType`, `PeriodKey`),
        KEY `IX_MON_ComplianceRate_Period` (`PeriodType`, `PeriodKey`)
    ) COMMENT = '达标率统计：日/月/年汇总，由 ComplianceRateWorker 增量维护';

/* ---------- 2. 参数 ---------- */

INSERT INTO `SYS_Config` (`ConfigKey`, `ConfigValue`, `Remark`, `UpdateTime`)
VALUES ('Collect.HistoryMaxRowsPerMetric', '1000000',
        '历史表每设备每指标的保留行数上限，0=关闭按行数裁剪；100万行≈1秒一报11.6天/60秒一报694天', NOW())
ON DUPLICATE KEY UPDATE `Remark` = VALUES(`Remark`);

INSERT INTO `SYS_Config` (`ConfigKey`, `ConfigValue`, `Remark`, `UpdateTime`)
VALUES ('Collect.ComplianceIntervalMinutes', '30',
        '达标率统计间隔（分钟），默认 30', NOW())
ON DUPLICATE KEY UPDATE `Remark` = VALUES(`Remark`);

INSERT INTO `SYS_Config` (`ConfigKey`, `ConfigValue`, `Remark`, `UpdateTime`)
VALUES ('Collect.ComplianceKeepDays', '3650',
        'MON_ComplianceRate 达标率保留天数，默认 3650（10 年）', NOW())
ON DUPLICATE KEY UPDATE `Remark` = VALUES(`Remark`);

/* ---------- 3. 菜单：达标率，排在「历史数据」之后 ---------- */

INSERT INTO `SYS_Menu` (`Id`, `ParentId`, `MenuName`, `Url`, `MenuType`, `PermissionCode`, `Icon`, `Sort`, `Status`)
VALUES (4003, 9001, '达标率', '/Data/Compliance', 1, 'data:compliance', 'bi-patch-check', 3, 1)
ON DUPLICATE KEY UPDATE `ParentId` = 9001, `MenuName` = '达标率', `Url` = '/Data/Compliance',
                        `PermissionCode` = 'data:compliance', `Sort` = 3, `Status` = 1;

/* 新菜单占 3，后面的顺延一位，避免排序冲突 */
UPDATE `SYS_Menu` SET `Sort` = 4 WHERE `Id` = 4001;  /* 数据修改记录 */
UPDATE `SYS_Menu` SET `Sort` = 5 WHERE `Id` = 11;    /* 在线记录 */
UPDATE `SYS_Menu` SET `Sort` = 6 WHERE `Id` = 4;     /* 报警管理 */
UPDATE `SYS_Menu` SET `Sort` = 7 WHERE `Id` = 4002;  /* 推送日志 */

/* 超级管理员可见；值班人员（角色 5）也给只读权限 */
INSERT IGNORE INTO `SYS_Role_Menu` (`RoleId`, `MenuId`) VALUES (1, 4003);
INSERT IGNORE INTO `SYS_Role_Menu` (`RoleId`, `MenuId`) VALUES (5, 4003);

SELECT '迁移完成：新增 MON_ComplianceRate、「达标率」菜单与历史表行数上限参数' AS result;

/* 打印保留相关参数，现场据此核对实际保留量 */
SELECT `ConfigKey`, `ConfigValue`, `Remark`
FROM `SYS_Config`
WHERE `ConfigKey` IN ('Collect.HistoryKeepDays', 'Collect.HistoryMaxRowsPerMetric',
                      'Collect.DataKeepDays', 'Collect.ComplianceKeepDays')
ORDER BY `ConfigKey`;
