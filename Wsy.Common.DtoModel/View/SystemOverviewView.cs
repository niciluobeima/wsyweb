using System;

namespace Wsy.Common.DtoModel
{
    /// <summary>
    /// 系统概览页要展示的规模数据（一次查询拿全）。
    ///
    /// 为什么单独做这个 DTO：概览页要回答"这套系统到底存了多少东西"，
    /// 涉及 6 张表的行数 + 库体积，用原生 SQL 一次查完比拼 6 次 EF 查询快得多，
    /// 也避免把一堆 COUNT 散在 Controller 里。
    ///
    /// 注意 SQL 里用的是 COUNT(*)，数据量大时会慢。当前量级（几千行）是毫秒级；
    /// 如果以后 MON_DataHistory 涨到百万级，把那一项换成 information_schema 的
    /// TABLE_ROWS 估算值（代价是数字不精确）。
    /// </summary>
    public class SystemOverviewView
    {
        /// <summary>设备总数</summary>
        public int DeviceCount { get; set; }

        /// <summary>报警总数</summary>
        public int AlarmCount { get; set; }

        /// <summary>历史数据行数（增长最快的表）</summary>
        public int HistoryCount { get; set; }

        /// <summary>系统用户数</summary>
        public int UserCount { get; set; }

        /// <summary>操作日志条数</summary>
        public int OperLogCount { get; set; }

        /// <summary>登录日志条数</summary>
        public int LoginLogCount { get; set; }

        /// <summary>整个库的体积（MB，含索引）</summary>
        public decimal DbSizeMB { get; set; }

        /// <summary>历史数据表占的体积（MB）</summary>
        public decimal HistorySizeMB { get; set; }

        /// <summary>MySQL 版本</summary>
        public string MySqlVersion { get; set; }
    }
}
