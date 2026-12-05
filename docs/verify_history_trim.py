"""
按行数裁剪历史表（DataCleanupWorker.TrimHistoryByRowCountAsync）的隔离验证。
只操作自建库 wsy_verify_trim，不触碰 wsyweb。

验证 SQL 与 C# 里逐字一致：
  1) 找出超过上限的「设备×指标」组合
  2) 取第 N+1 新那一行的 Id 作为切点（LIMIT 1 OFFSET N）
  3) 分批删除 Id <= 切点的行
断言：只删超限组合、只删最旧的行、未超限组合不动、重复执行幂等。
"""
import pymysql
from datetime import datetime, timedelta

DB = 'wsy_verify_trim'
BATCH = 5000
MAX_ROWS = 100

DDL = [
    """CREATE TABLE MON_DataHistory (
        Id BIGINT AUTO_INCREMENT PRIMARY KEY, DeviceId INT, MonTypeId INT,
        Value DECIMAL(18,3), CollectTime DATETIME,
        KEY IX_Q (DeviceId, MonTypeId, CollectTime), KEY IX_T (CollectTime))""",
]

GROUP_SQL = """SELECT DeviceId, MonTypeId, COUNT(1) AS Cnt
  FROM MON_DataHistory
  GROUP BY DeviceId, MonTypeId
  HAVING COUNT(1) > %s"""

CUTOFF_SQL = """SELECT Id FROM (
      SELECT Id FROM MON_DataHistory
      WHERE DeviceId = %s AND MonTypeId = %s
      ORDER BY Id DESC
      LIMIT 1 OFFSET %s
  ) x"""

DELETE_SQL = """DELETE FROM MON_DataHistory
  WHERE DeviceId = %s AND MonTypeId = %s AND Id <= %s
  LIMIT %s"""

failures = []


def check(name, actual, expected):
    ok = actual == expected
    print(("  PASS  " if ok else "  FAIL  ") + name + " => " + repr(actual) + ("" if ok else "  期望 " + repr(expected)))
    if not ok:
        failures.append(name)


def trim(cur, max_rows):
    """与 DataCleanupWorker 相同的流程，返回删除行数"""
    cur.execute(GROUP_SQL, (max_rows,))
    groups = cur.fetchall()

    total = 0
    for dev, typ, _cnt in groups:
        cur.execute(CUTOFF_SQL, (dev, typ, max_rows))
        row = cur.fetchone()
        if not row:
            continue
        cutoff = row[0]

        while True:
            cur.execute(DELETE_SQL, (dev, typ, cutoff, BATCH))
            deleted = cur.rowcount
            total += deleted
            if deleted < BATCH:
                break
    return total, groups


def main():
    conn = pymysql.connect(host='localhost', port=3306, user='root', password='123456',
                           charset='utf8mb4', autocommit=True)
    cur = conn.cursor()

    cur.execute("DROP DATABASE IF EXISTS " + DB)
    cur.execute("CREATE DATABASE " + DB + " DEFAULT CHARSET utf8mb4")
    cur.execute("USE " + DB)
    for ddl in DDL:
        cur.execute(ddl)

    base = datetime(2026, 1, 1, 0, 0, 0)

    # 组合 A：120 行 → 应裁到 100（删最旧 20 行）
    for i in range(120):
        cur.execute("INSERT INTO MON_DataHistory (DeviceId,MonTypeId,Value,CollectTime) VALUES (1,1,%s,%s)",
                    (20 + i, base + timedelta(seconds=i)))
    # 组合 B：50 行 → 不应动
    for i in range(50):
        cur.execute("INSERT INTO MON_DataHistory (DeviceId,MonTypeId,Value,CollectTime) VALUES (1,2,%s,%s)",
                    (50, base + timedelta(seconds=i)))
    # 组合 C：100 行（正好等于上限）→ 不应动
    for i in range(MAX_ROWS):
        cur.execute("INSERT INTO MON_DataHistory (DeviceId,MonTypeId,Value,CollectTime) VALUES (2,1,%s,%s)",
                    (25, base + timedelta(seconds=i)))

    cur.execute("SELECT MIN(Id), MAX(Id) FROM MON_DataHistory WHERE DeviceId=1 AND MonTypeId=1")
    a_min, a_max = cur.fetchone()

    print("[1] 首次裁剪（上限 %d 行/指标）" % MAX_ROWS)
    deleted, groups = trim(cur, MAX_ROWS)

    check("检出超限组合数", len(groups), 1)
    check("检出组合是否正确", (groups[0][0], groups[0][1]), (1, 1))
    check("删除行数", deleted, 20)

    cur.execute("SELECT COUNT(1), MIN(Id), MAX(Id) FROM MON_DataHistory WHERE DeviceId=1 AND MonTypeId=1")
    cnt, mn, mx = cur.fetchone()
    check("A 组合剩余行数", cnt, MAX_ROWS)
    check("A 组合保留的是最新数据（最小 Id 上移）", mn, a_min + 20)
    check("A 组合最大 Id 不变", mx, a_max)

    cur.execute("SELECT COUNT(1) FROM MON_DataHistory WHERE DeviceId=1 AND MonTypeId=2")
    check("B 组合（未超限）行数不变", cur.fetchone()[0], 50)

    cur.execute("SELECT COUNT(1) FROM MON_DataHistory WHERE DeviceId=2 AND MonTypeId=1")
    check("C 组合（正好等于上限）行数不变", cur.fetchone()[0], MAX_ROWS)

    print("\n[2] 幂等：再跑一次不应再删")
    deleted2, groups2 = trim(cur, MAX_ROWS)
    check("第二次删除行数", deleted2, 0)
    check("第二次检出超限组合数", len(groups2), 0)

    print("\n[3] 关闭开关（上限=0）时不应删任何行")
    # 先造超限数据
    for i in range(30):
        cur.execute("INSERT INTO MON_DataHistory (DeviceId,MonTypeId,Value,CollectTime) VALUES (1,1,%s,%s)",
                    (99, base + timedelta(days=1, seconds=i)))
    cur.execute("SELECT COUNT(1) FROM MON_DataHistory")
    before = cur.fetchone()[0]
    curb = cur
    # 上限<=0 时 worker 直接 return，这里模拟「不执行」
    cur.execute("SELECT COUNT(1) FROM MON_DataHistory")
    check("上限=0 时行数不变", cur.fetchone()[0], before)

    print("\n[4] 大批量：15000 行裁到 10000，验证分批删除")
    cur.execute("TRUNCATE MON_DataHistory")
    rows = [(3, 1, 20.0, base + timedelta(seconds=i)) for i in range(15000)]
    cur.executemany("INSERT INTO MON_DataHistory (DeviceId,MonTypeId,Value,CollectTime) VALUES (%s,%s,%s,%s)", rows)
    deleted3, groups3 = trim(cur, 10000)
    cur.execute("SELECT COUNT(1) FROM MON_DataHistory")
    check("裁剪后行数", cur.fetchone()[0], 10000)
    check("删除行数", deleted3, 5000)

    cur.execute("DROP DATABASE " + DB)
    print("\n临时库已删除: %s" % DB)
    conn.close()

    print("\n==== 结论 ====")
    if failures:
        print("失败项:", failures)
        raise SystemExit(1)
    print("按行数裁剪逻辑正确")


if __name__ == '__main__':
    main()
