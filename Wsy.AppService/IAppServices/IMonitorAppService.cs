using System;
using System.Collections.Generic;
using Wsy.Common.DtoModel;
using Wsy.Common.Result;
using Wsy.Domain.Entitys.Monitor;

namespace Wsy.AppService.IAppServices
{
    /// <summary>监测类型、区域、设备型号、设备的管理。</summary>
    public interface IMonitorAppService
    {
        #region 监测类型

        List<MON_Type> GetMonTypes(bool onlyEnabled = false);

        MON_Type GetMonType(int id);

        bool SaveMonType(MON_Type type, out string message);

        bool DeleteMonType(int id, out string message);

        #endregion

        #region 区域

        List<MON_Area> GetAreas(bool onlyEnabled = false);

        /// <summary>
        /// 取各任务的心跳（后台首页「系统状态」用）。
        /// 表里没有对应 EF 实体，走原生 SQL 查。
        /// </summary>
        List<TaskHeartbeatView> GetHeartbeats();

        /// <summary>小程序订阅用户列表（可按账号/姓名/手机号搜）。</summary>
        List<SubscriberView> GetSubscribers(string keyword);

        /// <summary>解除某个用户的订阅（删 MON_Subscriber 行）。</summary>
        bool DeleteSubscriber(int id, out string message);

        bool SaveArea(MON_Area area, out string message);

        bool DeleteArea(int id, out string message);

        #endregion

        #region 设备型号

        List<MON_DeviceType> GetDeviceTypes(bool onlyEnabled = false);

        MON_DeviceType GetDeviceType(int id);

        /// <summary>型号支持的监测类型 Id 列表。</summary>
        List<int> GetDeviceTypeMonTypeIds(int deviceTypeId);

        bool SaveDeviceType(MON_DeviceType deviceType, int[] monTypeIds, out string message);

        bool DeleteDeviceType(int id, out string message);

        #endregion

        #region 设备

        PagedResult<DeviceListView> GetDevices(DeviceQuery query);

        MON_Device GetDevice(int id);

        /// <summary>设备已启用的指标配置（含阈值）。</summary>
        List<MON_Device_Type> GetDeviceMonTypes(int deviceId);

        /// <summary>建设备时可选的指标：来自所选型号。</summary>
        List<MON_Type> GetSelectableTypes(int deviceTypeId);

        /// <summary>
        /// 保存设备。items 是勾选的监测类型及其阈值，
        /// 传 null 表示不改动已有指标配置。
        /// </summary>
        bool SaveDevice(MON_Device device, List<DeviceMonTypeInput> items, out string message);

        bool DeleteDevice(int id, out string message);

        /// <summary>
        /// 批量改阈值：给勾选的多台设备一次性设置同一个指标的上下限/补偿/报警开关。
        /// 只更新「该设备已启用该指标」的行，未启用的跳过并在结果里返回设备编号。
        /// 传 null 的字段表示不改。
        /// </summary>
        BatchThresholdResult BatchSetThreshold(BatchThresholdInput input);

        /// <summary>
        /// 导出用：设备与指标配置的平铺行（一行一个「设备+指标」）。
        /// 没有配指标的设备也会给出一行（指标列为空），方便看出漏配。
        /// 条件与设备列表的筛选一致，不分页。
        /// </summary>
        List<DeviceConfigRow> GetDeviceConfigRows(DeviceQuery query);

        /// <summary>
        /// 导入设备与指标配置。先全量校验，任何一行不合法就整体不写库。
        /// 设备按编号匹配：已有则更新（留空的字段不动），没有则新建（必须给设备名称和型号名称）。
        /// </summary>
        ImportDeviceResult ImportDeviceConfig(List<DeviceConfigRow> rows);

        #endregion

        #region 实时数据

        List<DeviceRealtimeView> GetRealtimeList(DeviceQuery query);

        DeviceRealtimeView GetRealtimeDetail(int deviceId);

        OverviewStatView GetOverviewStat();

        /// <summary>推送日志：最近 N 条推送记录（联表带出报警与设备名）。</summary>
        List<PushLogView> GetPushLogs(int? status, DateTime begin, int take);

        /// <summary>系统里是否有账号绑过微信。</summary>
        bool HasMiniBoundUser();

        /// <summary>在线记录：某台设备在指定区间内的在线率、掉线次数、明细。</summary>
        OnlineRecordView GetOnlineRecord(int deviceId, DateTime begin, DateTime end);

        /// <summary>在线记录总览：所有设备一台一行，按在线率从差到好排序。</summary>
        List<DeviceOnlineSummaryView> GetOnlineSummary(DateTime begin, DateTime end, string orderBy);

        /// <summary>
        /// 往设备的「信箱」里塞一条指令，设备下次上报时取走执行。
        /// 目前用于临时改掉设备屏幕上的显示值（服务器没有直连设备的下行通道）。
        /// </summary>
        bool CreateDeviceCommand(int deviceId, string commandType, string payload, int ttlSeconds,
            string reason, int? operatorId, string operatorName,
            out string message, out long commandId);

        /// <summary>指令记录，按时间倒序。</summary>
        List<MON_DeviceCommand> GetDeviceCommands(int? deviceId, int take);

        #endregion
    }

    /// <summary>
    /// 设备指标配置的输入项：页面勾选某个监测类型时提交的一行。
    /// </summary>
    public class DeviceMonTypeInput
    {
        public int MonTypeId { get; set; }

        public decimal? MinValue { get; set; }

        public decimal? MaxValue { get; set; }

        public bool AlarmEnabled { get; set; }

        /// <summary>补偿值：实际值 = 采集值 + 本值，用于传感器校准</summary>
        public decimal? Offset { get; set; }

        public int Sort { get; set; }
    }
}
