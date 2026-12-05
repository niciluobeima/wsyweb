using System;
using System.ComponentModel.DataAnnotations.Schema;
using Wsy.Domain.Entitys.Base;

namespace Wsy.Domain.Entitys.Monitor
{
    /// <summary>
    /// 下发给设备的指令。目前只有一种用途：临时改掉设备屏幕上的显示值。
    ///
    /// 为什么需要这张表：设备和服务器之间原本只有「设备→服务器」的上行链路，
    /// 服务器没有任何办法把东西送到设备上。这张表充当"信箱"——
    /// 后台写一条指令进去，设备下次上报时顺手取走并执行，取走后标记为已下发。
    ///
    /// 一条指令只会被取走一次（取走即置 DispatchTime），避免设备每次上报都重复执行。
    /// 没有取走就过期了，或者取走了但没回执，后台都能看出来。
    /// </summary>
    [Table("MON_DeviceCommand")]
    public class MON_DeviceCommand : EntityBase
    {
        public int DeviceId { get; set; }

        /// <summary>设备编号（对应上报报文里的 BN），设备按它取自己的指令</summary>
        public string DeviceNo { get; set; }

        /// <summary>指令类型：setv = 固定显示值，clear = 恢复实测</summary>
        public string CommandType { get; set; }

        /// <summary>
        /// 指令内容，原样下发给设备。setv 的格式是「温度|湿度」，如 "25.5|60.0"。
        /// 不做结构化拆分，是为了让固件不用解析 JSON —— 8051 资源紧张，一个 sscanf 就够。
        /// </summary>
        public string Payload { get; set; }

        /// <summary>有效秒数，到期自动失效，避免设备永远停在假值上</summary>
        public int TtlSeconds { get; set; }

        /// <summary>
        /// 状态：0 待取走 / 1 已下发（设备已取走）/ 2 已回执 / 3 已过期 / 4 已取消
        /// </summary>
        public int Status { get; set; }

        /// <summary>下发原因，必填，用于事后追溯</summary>
        public string Reason { get; set; }

        public int? OperatorId { get; set; }

        public string OperatorName { get; set; }

        public DateTime CreateTime { get; set; }

        /// <summary>设备取走指令的时间，为空表示还没人取</summary>
        public DateTime? DispatchTime { get; set; }

        /// <summary>设备回执时间</summary>
        public DateTime? AckTime { get; set; }

        /// <summary>设备回执内容，成功/失败原因，便于排障</summary>
        public string AckResult { get; set; }
    }
}
