using System;
using System.Collections.Generic;

namespace Wsy.Common.DtoModel
{
    /// <summary>所有列表查询的公共分页参数。</summary>
    public class PageQuery
    {
        private int _pageIndex = 1;
        private int _pageSize = 20;

        /// <summary>页码，从 1 开始</summary>
        public int PageIndex
        {
            get { return _pageIndex < 1 ? 1 : _pageIndex; }
            set { _pageIndex = value; }
        }

        /// <summary>每页条数，限制在 1~200</summary>
        public int PageSize
        {
            get
            {
                if (_pageSize < 1) return 20;
                return _pageSize > 200 ? 200 : _pageSize;
            }
            set { _pageSize = value; }
        }

        /// <summary>关键字（设备名/编号/位置模糊匹配）</summary>
        public string Keyword { get; set; }

        public int Skip
        {
            get { return (PageIndex - 1) * PageSize; }
        }
    }

    /// <summary>设备列表查询条件。</summary>
    public class DeviceQuery : PageQuery
    {
        public int? AreaId { get; set; }

        public int? DeviceTypeId { get; set; }

        /// <summary>1 在线 / 0 离线 / null 不限</summary>
        public int? OnlineStatus { get; set; }

        /// <summary>1 启用 / 0 停用 / null 不限</summary>
        public int? Status { get; set; }
    }

    /// <summary>历史数据查询条件。</summary>
    public class DataQuery : PageQuery
    {
        public int DeviceId { get; set; }

        /// <summary>为空表示该设备全部已启用指标</summary>
        public int? MonTypeId { get; set; }

        public DateTime? BeginTime { get; set; }

        public DateTime? EndTime { get; set; }
    }

    /// <summary>报警查询条件。</summary>
    public class AlarmQuery : PageQuery
    {
        public int? DeviceId { get; set; }

        public int? MonTypeId { get; set; }

        /// <summary>0 未处理 / 1 已处理 / 2 已忽略 / null 不限</summary>
        public int? Status { get; set; }

        public int? AlarmLevel { get; set; }

        public DateTime? BeginTime { get; set; }

        public DateTime? EndTime { get; set; }
    }
}
