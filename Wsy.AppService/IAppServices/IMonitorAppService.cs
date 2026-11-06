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

        #endregion

        #region 实时数据

        List<DeviceRealtimeView> GetRealtimeList(DeviceQuery query);

        DeviceRealtimeView GetRealtimeDetail(int deviceId);

        OverviewStatView GetOverviewStat();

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
