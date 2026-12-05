using System;
using System.ComponentModel.DataAnnotations.Schema;
using Wsy.Domain.Entitys.Base;

namespace Wsy.Domain.Entitys.Monitor
{
    /// <summary>
    /// 设备在线状态变更记录。
    ///
    /// 只在状态翻转时写一行（在线→离线、离线→在线），不存心跳，所以数据量很小：
    /// 26 台设备每天各掉线 2 次，一年也就 1.9 万行。
    /// 用途是回答「这台设备昨天掉了几次、每次多久、这个月可用率多少」——
    /// 光看 MON_Device.OnlineStatus 只能知道此刻在不在线，历史一覆盖就没了。
    /// </summary>
    [Table("MON_DeviceStatusLog")]
    public class MON_DeviceStatusLog : EntityBase
    {
        public int DeviceId { get; set; }

        /// <summary>1 上线 / 0 离线</summary>
        public int Status { get; set; }

        /// <summary>状态变化时间</summary>
        public DateTime ChangeTime { get; set; }
    }
}
