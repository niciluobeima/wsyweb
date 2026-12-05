-- ============================================================
-- 099 清理示例数据（部署前必跑）
--
-- 编号放在 099，是故意的：部署到客户机器时按编号顺序执行
-- `DBScript/5.Data/*.sql`，这个脚本会排在最后一个自动执行，
-- **不依赖任何人记得**"部署前要删演示数据"。
--
-- 删的是什么：Remark 以「示例数据」开头的账号（张三/李四/王五那三条），
-- 以及它们的角色关联、登录日志、订阅记录。真实用户不受影响。
--
-- ⚠️ 本机开发时不要手动跑 —— 跑了演示数据就没了，还得重建。
--    只有在准备交付到客户机器时才需要。
--
-- 幂等：没有示例数据时，所有 DELETE 都是 0 行，不会报错。
-- ============================================================

USE `wsyweb`;

/* ---------- 1. 先删子表（避免留下孤儿记录） ---------- */

DELETE ur
FROM `SYS_User_Role` ur
JOIN `SYS_User` u ON u.Id = ur.UserId
WHERE u.Remark LIKE '示例数据%';

DELETE ud
FROM `SYS_User_Device` ud
JOIN `SYS_User` u ON u.Id = ud.UserId
WHERE u.Remark LIKE '示例数据%';

DELETE l
FROM `SYS_LoginLog` l
JOIN `SYS_User` u ON u.Id = l.UserId
WHERE u.Remark LIKE '示例数据%';

DELETE s
FROM `MON_Subscriber` s
JOIN `SYS_User` u ON u.Id = s.UserId
WHERE u.Remark LIKE '示例数据%';

/* ---------- 2. 再删主表 ---------- */

DELETE FROM `SYS_User` WHERE `Remark` LIKE '示例数据%';

/* ---------- 3. 自检：结果为 0 才算干净 ---------- */

SELECT
    (SELECT COUNT(*) FROM `SYS_User` WHERE `Remark` LIKE '示例数据%')        AS 剩余示例用户,
    (SELECT COUNT(*) FROM `MON_Subscriber` WHERE OpenId LIKE 'oDemo%')        AS 剩余示例订阅,
    (SELECT COUNT(*) FROM `SYS_LoginLog` WHERE Message LIKE '%示例%')         AS 剩余示例日志;

-- 如果「剩余示例用户」不为 0，大概率是该用户有报警处理记录（MON_Alarm.HandleUserId），
-- 那种情况要先在后台把报警记录的处理人改掉，或者保留账号改为停用。
