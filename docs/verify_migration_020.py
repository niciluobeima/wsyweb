"""
迁移脚本 020 的隔离验证：在临时库执行两遍，确认能跑通且幂等。
只操作自建库 wsy_verify_mig，不触碰 wsyweb。
"""
import re
import pymysql

SRC = 'DBScript/5.Data/020_HistoryRowLimitAndCompliance_mysql.sql'
DB = 'wsy_verify_mig'

BASE_DDL = [
    """CREATE TABLE SYS_Config (
        Id INT AUTO_INCREMENT PRIMARY KEY, ConfigKey VARCHAR(100) NOT NULL,
        ConfigValue VARCHAR(2000) NULL, Remark VARCHAR(200) NULL,
        UpdateTime DATETIME DEFAULT CURRENT_TIMESTAMP,
        UNIQUE KEY UQ_SYS_Config_Key (ConfigKey))""",
    """CREATE TABLE SYS_Menu (
        Id INT AUTO_INCREMENT PRIMARY KEY, ParentId INT DEFAULT 0, MenuName VARCHAR(50) NOT NULL,
        Url VARCHAR(200) NULL, Icon VARCHAR(50) NULL, Sort INT DEFAULT 0, MenuType INT DEFAULT 1,
        PermissionCode VARCHAR(100) NULL, Status INT DEFAULT 1, Remark VARCHAR(200) NULL)""",
    """CREATE TABLE SYS_Role_Menu (
        Id INT AUTO_INCREMENT PRIMARY KEY, RoleId INT, MenuId INT,
        UNIQUE KEY UQ_Role_Menu (RoleId, MenuId))""",
]

SEED = [
    "INSERT INTO SYS_Config (ConfigKey, ConfigValue, Remark) VALUES ('Collect.HistoryKeepDays','365','明细保留')",
    "INSERT INTO SYS_Config (ConfigKey, ConfigValue, Remark) VALUES ('Collect.DataKeepDays','7','实时保留')",
    "INSERT INTO SYS_Menu (Id,ParentId,MenuName,Url,Sort) VALUES (9001,0,'监控中心',NULL,2)",
    "INSERT INTO SYS_Menu (Id,ParentId,MenuName,Url,Sort) VALUES (3,9001,'历史数据','/Data/History',2)",
    "INSERT INTO SYS_Menu (Id,ParentId,MenuName,Url,Sort) VALUES (4001,9001,'数据修改记录','/Data/EditLogs',3)",
    "INSERT INTO SYS_Menu (Id,ParentId,MenuName,Url,Sort) VALUES (11,9001,'在线记录','/Online/Index',4)",
    "INSERT INTO SYS_Menu (Id,ParentId,MenuName,Url,Sort) VALUES (4,9001,'报警管理','/Alarm/Index',5)",
    "INSERT INTO SYS_Menu (Id,ParentId,MenuName,Url,Sort) VALUES (4002,9001,'推送日志','/Alarm/PushLogs',6)",
]

failures = []


def check(name, actual, expected):
    ok = actual == expected
    print(("  PASS  " if ok else "  FAIL  ") + name + " => " + repr(actual) + ("" if ok else "  期望 " + repr(expected)))
    if not ok:
        failures.append(name)


def split_statements(text):
    """去掉块注释后按分号切分（本脚本没有存储过程/触发器，不需要 DELIMITER）"""
    text = re.sub(r'/\*.*?\*/', '', text, flags=re.S)
    lines = [ln for ln in text.splitlines() if not ln.strip().startswith('--')]
    out = []
    for stmt in '\n'.join(lines).split(';'):
        s = stmt.strip()
        if s:
            out.append(s)
    return out


def main():
    sql_text = open(SRC, encoding='utf-8').read()
    sql_text = sql_text.replace('`wsyweb`', '`%s`' % DB).replace('wsyweb;', DB + ';')
    statements = split_statements(sql_text)

    conn = pymysql.connect(host='localhost', port=3306, user='root', password='123456',
                           charset='utf8mb4', autocommit=True)
    cur = conn.cursor()

    cur.execute("DROP DATABASE IF EXISTS " + DB)
    cur.execute("CREATE DATABASE " + DB + " DEFAULT CHARSET utf8mb4")
    cur.execute("USE " + DB)

    for ddl in BASE_DDL:
        cur.execute(ddl)
    for ins in SEED:
        cur.execute(ins)

    print("临时库已创建: %s，待执行语句 %d 条\n" % (DB, len(statements)))

    for round_no in (1, 2):
        print("[第 %d 遍执行]" % round_no)
        for i, stmt in enumerate(statements, 1):
            try:
                cur.execute(stmt)
            except Exception as ex:
                print("  FAIL  第 %d 条执行失败: %s\n  SQL: %s" % (i, ex, stmt[:200]))
                failures.append("语句%d" % i)
                raise SystemExit(1)
        print("  全部语句执行成功")

    # 断言：只建了达标率表，没有聚合表
    cur.execute("SELECT TABLE_NAME FROM information_schema.TABLES WHERE TABLE_SCHEMA=%s ORDER BY TABLE_NAME", (DB,))
    # 本机 MySQL 的 lower_case_table_names=1，表名落库为小写，比对时忽略大小写
    tables = [r[0].lower() for r in cur.fetchall()]
    check("已建 MON_ComplianceRate", 'mon_compliancerate' in tables, True)
    check("未建 MON_DataHourly", 'mon_datahourly' in tables, False)
    check("未建 MON_DataDay", 'mon_dataday' in tables, False)

    cur.execute("SELECT COUNT(*) FROM SYS_Config WHERE ConfigKey LIKE 'Collect.%'")
    check("Collect 参数条数(2 原有 + 3 新增)", cur.fetchone()[0], 5)

    cur.execute("SELECT ConfigValue FROM SYS_Config WHERE ConfigKey='Collect.HistoryKeepDays'")
    check("现场已有值未被覆盖", cur.fetchone()[0], '365')

    cur.execute("SELECT ConfigValue FROM SYS_Config WHERE ConfigKey='Collect.HistoryMaxRowsPerMetric'")
    check("行数上限默认值", cur.fetchone()[0], '1000000')

    cur.execute("SELECT ConfigValue FROM SYS_Config WHERE ConfigKey='Collect.ComplianceKeepDays'")
    check("达标率保留默认值", cur.fetchone()[0], '3650')

    cur.execute("SELECT COUNT(*) FROM SYS_Config WHERE ConfigKey IN ('Collect.HourlyKeepDays','Collect.DailyKeepDays','Collect.AggregateEnabled')")
    check("未写入聚合相关参数", cur.fetchone()[0], 0)

    cur.execute("SELECT MenuName, Url, PermissionCode, Sort FROM SYS_Menu WHERE Id=4003")
    check("达标率菜单", cur.fetchone(), ('达标率', '/Data/Compliance', 'data:compliance', 3))

    cur.execute("SELECT Id, Sort FROM SYS_Menu WHERE Id IN (4001,11,4,4002) ORDER BY Id")
    check("后续菜单顺延", cur.fetchall(), ((4, 6), (11, 5), (4001, 4), (4002, 7)))

    cur.execute("SELECT COUNT(*) FROM SYS_Role_Menu WHERE MenuId=4003")
    check("角色授权条数(两遍后不重复)", cur.fetchone()[0], 2)

    cur.execute("DROP DATABASE " + DB)
    print("\n临时库已删除: %s" % DB)
    conn.close()

    print("\n==== 结论 ====")
    if failures:
        print("失败项:", failures)
        raise SystemExit(1)
    print("迁移脚本可执行且幂等")


if __name__ == '__main__':
    main()
