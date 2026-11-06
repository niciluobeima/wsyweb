using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using Wsy.AppService.IAppServices;
using Wsy.Common.Constants;
using Wsy.Common.DtoModel;
using Wsy.Common.Result;
using Wsy.Domain.Entitys.Monitor;
using Wsy.Infrastructure.DBUtility;
using Wsy.Infrastructure.Repositories.Monitor;

namespace Wsy.AppService.AppServices
{
    /// <summary>
    /// 监测业务实现。整套「监测类型可选」的三层结构在这里落地：
    ///
    ///   第一层 MON_Type          —— 系统里有哪些监测类型（温度/湿度/PM2.5…）
    ///   第二层 MON_DeviceType_Type —— 某个型号能测哪几项（建型号时勾选）
    ///   第三层 MON_Device_Type    —— 某台设备实际启用哪几项 + 独立阈值
    ///
    /// 所以同一个「四合一气体探测器」型号，现场 A 车间可以只启用 CO 和 H2S，
    /// B 车间可以四项全开，互不影响。
    /// </summary>
    public class MonitorAppService : IMonitorAppService
    {
        private readonly WsyContext _db;
        private readonly MonRepository _mon;

        public MonitorAppService(WsyContext db)
        {
            _db = db;
            _mon = new MonRepository(db);
        }

        #region 监测类型

        public List<MON_Type> GetMonTypes(bool onlyEnabled = false)
        {
            var q = _db.MON_Type.AsNoTracking().AsQueryable();
            if (onlyEnabled) q = q.Where(x => x.Status == AppConstants.StatusEnabled);
            return q.OrderBy(x => x.Sort).ThenBy(x => x.Id).ToList();
        }

        public MON_Type GetMonType(int id)
        {
            return _db.MON_Type.AsNoTracking().FirstOrDefault(x => x.Id == id);
        }

        public bool SaveMonType(MON_Type type, out string message)
        {
            message = "";

            if (type == null || string.IsNullOrWhiteSpace(type.TypeName))
            {
                message = "类型名称不能为空";
                return false;
            }

            if (string.IsNullOrWhiteSpace(type.TypeCode))
            {
                message = "类型编码不能为空";
                return false;
            }

            type.TypeCode = type.TypeCode.Trim().ToLower();

            bool dupCode = _db.MON_Type.Any(x => x.TypeCode == type.TypeCode && x.Id != type.Id);
            if (dupCode)
            {
                message = "类型编码「" + type.TypeCode + "」已被占用";
                return false;
            }

            if (type.DefaultMin.HasValue && type.DefaultMax.HasValue && type.DefaultMin > type.DefaultMax)
            {
                message = "默认下限不能大于上限";
                return false;
            }

            if (type.Id == 0)
            {
                _db.MON_Type.Add(type);
            }
            else
            {
                var entity = _db.MON_Type.Find(type.Id);
                if (entity == null)
                {
                    message = "类型不存在";
                    return false;
                }

                entity.TypeName = type.TypeName;
                entity.Unit = type.Unit;
                entity.DataType = type.DataType;
                entity.DecimalDigits = type.DecimalDigits;
                entity.DefaultMin = type.DefaultMin;
                entity.DefaultMax = type.DefaultMax;
                entity.Icon = type.Icon;
                entity.Sort = type.Sort;
                entity.Status = type.Status;
                entity.Remark = type.Remark;
                // TypeCode 一旦生成不再允许修改，否则历史数据对不上
            }

            _db.SaveChanges();
            message = "保存成功";
            return true;
        }

        public bool DeleteMonType(int id, out string message)
        {
            message = "";

            bool usedByType = _db.MON_DeviceType_Type.Any(x => x.MonTypeId == id);
            bool usedByDevice = _db.MON_Device_Type.Any(x => x.MonTypeId == id);
            bool hasData = _db.MON_Data.Any(x => x.MonTypeId == id);

            if (usedByType || usedByDevice || hasData)
            {
                message = "该监测类型已被设备型号或设备使用，不能删除。可改为「停用」";
                return false;
            }

            var entity = _db.MON_Type.Find(id);
            if (entity == null)
            {
                message = "类型不存在";
                return false;
            }

            _db.MON_Type.Remove(entity);
            _db.SaveChanges();

            message = "已删除";
            return true;
        }

        #endregion

        #region 区域

        public List<MON_Area> GetAreas(bool onlyEnabled = false)
        {
            var q = _db.MON_Area.AsNoTracking().AsQueryable();
            if (onlyEnabled) q = q.Where(x => x.Status == AppConstants.StatusEnabled);
            return q.OrderBy(x => x.Sort).ThenBy(x => x.Id).ToList();
        }

        public bool SaveArea(MON_Area area, out string message)
        {
            message = "";

            if (area == null || string.IsNullOrWhiteSpace(area.AreaName))
            {
                message = "区域名称不能为空";
                return false;
            }

            bool dup = _db.MON_Area.Any(x => x.AreaName == area.AreaName && x.Id != area.Id);
            if (dup)
            {
                message = "区域名称已存在";
                return false;
            }

            if (area.Id == 0)
            {
                area.CreateTime = DateTime.Now;
                _db.MON_Area.Add(area);
            }
            else
            {
                var entity = _db.MON_Area.Find(area.Id);
                if (entity == null)
                {
                    message = "区域不存在";
                    return false;
                }

                entity.AreaName = area.AreaName;
                entity.AreaCode = area.AreaCode;
                entity.Sort = area.Sort;
                entity.Status = area.Status;
                entity.Remark = area.Remark;
                entity.UpdateTime = DateTime.Now;
            }

            _db.SaveChanges();
            message = "保存成功";
            return true;
        }

        public bool DeleteArea(int id, out string message)
        {
            message = "";

            if (_db.MON_Device.Any(x => x.AreaId == id))
            {
                message = "该区域下还有设备，不能删除";
                return false;
            }

            var entity = _db.MON_Area.Find(id);
            if (entity == null)
            {
                message = "区域不存在";
                return false;
            }

            _db.MON_Area.Remove(entity);
            _db.SaveChanges();

            message = "已删除";
            return true;
        }

        #endregion

        #region 设备型号

        public List<MON_DeviceType> GetDeviceTypes(bool onlyEnabled = false)
        {
            var q = _db.MON_DeviceType.AsNoTracking().AsQueryable();
            if (onlyEnabled) q = q.Where(x => x.Status == AppConstants.StatusEnabled);

            var list = q.OrderBy(x => x.Id).ToList();
            if (list.Count == 0) return list;

            // 给每个型号补上「可测类型名」摘要，页面一列就能看懂
            var ids = list.Select(x => x.Id).ToList();
            var rows = (from dt in _db.MON_DeviceType_Type.AsNoTracking()
                        join t in _db.MON_Type.AsNoTracking() on dt.MonTypeId equals t.Id
                        where ids.Contains(dt.DeviceTypeId)
                        orderby dt.Sort
                        select new { dt.DeviceTypeId, t.TypeName })
                       .ToList()
                       .GroupBy(x => x.DeviceTypeId)
                       .ToDictionary(g => g.Key, g => string.Join("、", g.Select(x => x.TypeName)));

            foreach (var item in list)
            {
                item.TypeNames = rows.ContainsKey(item.Id) ? rows[item.Id] : "";
            }

            return list;
        }

        public MON_DeviceType GetDeviceType(int id)
        {
            return _db.MON_DeviceType.AsNoTracking().FirstOrDefault(x => x.Id == id);
        }

        public List<int> GetDeviceTypeMonTypeIds(int deviceTypeId)
        {
            return _db.MON_DeviceType_Type.AsNoTracking()
                     .Where(x => x.DeviceTypeId == deviceTypeId)
                     .OrderBy(x => x.Sort)
                     .Select(x => x.MonTypeId)
                     .ToList();
        }

        public bool SaveDeviceType(MON_DeviceType deviceType, int[] monTypeIds, out string message)
        {
            message = "";

            if (deviceType == null || string.IsNullOrWhiteSpace(deviceType.TypeName))
            {
                message = "型号名称不能为空";
                return false;
            }

            if (monTypeIds == null || monTypeIds.Length == 0)
            {
                message = "请至少勾选一项监测类型，否则该型号的设备采集不到任何数据";
                return false;
            }

            if (deviceType.Id == 0)
            {
                deviceType.CreateTime = DateTime.Now;
                _db.MON_DeviceType.Add(deviceType);
                _db.SaveChanges();
            }
            else
            {
                var entity = _db.MON_DeviceType.Find(deviceType.Id);
                if (entity == null)
                {
                    message = "型号不存在";
                    return false;
                }

                entity.TypeName = deviceType.TypeName;
                entity.Model = deviceType.Model;
                entity.Brand = deviceType.Brand;
                entity.Status = deviceType.Status;
                entity.Remark = deviceType.Remark;
                entity.UpdateTime = DateTime.Now;
                _db.SaveChanges();
            }

            // 重建型号-类型关联
            var old = _db.MON_DeviceType_Type.Where(x => x.DeviceTypeId == deviceType.Id).ToList();
            if (old.Count > 0) _db.MON_DeviceType_Type.RemoveRange(old);

            int sort = 0;
            foreach (int typeId in monTypeIds.Distinct())
            {
                _db.MON_DeviceType_Type.Add(new MON_DeviceType_Type
                {
                    DeviceTypeId = deviceType.Id,
                    MonTypeId = typeId,
                    Sort = sort++
                });
            }
            _db.SaveChanges();

            message = "保存成功";
            return true;
        }

        public bool DeleteDeviceType(int id, out string message)
        {
            message = "";

            if (_db.MON_Device.Any(x => x.DeviceTypeId == id))
            {
                message = "该型号下还有设备，不能删除";
                return false;
            }

            var entity = _db.MON_DeviceType.Find(id);
            if (entity == null)
            {
                message = "型号不存在";
                return false;
            }

            _db.MON_DeviceType_Type.RemoveRange(_db.MON_DeviceType_Type.Where(x => x.DeviceTypeId == id).ToList());
            _db.MON_DeviceType.Remove(entity);
            _db.SaveChanges();

            message = "已删除";
            return true;
        }

        #endregion

        #region 设备

        public PagedResult<DeviceListView> GetDevices(DeviceQuery query)
        {
            return _mon.GetDevices(query);
        }

        public MON_Device GetDevice(int id)
        {
            return _db.MON_Device.AsNoTracking().FirstOrDefault(x => x.Id == id);
        }

        public List<MON_Device_Type> GetDeviceMonTypes(int deviceId)
        {
            return _mon.GetDeviceTypes(deviceId);
        }

        public List<MON_Type> GetSelectableTypes(int deviceTypeId)
        {
            if (deviceTypeId <= 0) return new List<MON_Type>();
            return _mon.GetTypesByDeviceType(deviceTypeId);
        }

        public bool SaveDevice(MON_Device device, List<DeviceMonTypeInput> items, out string message)
        {
            message = "";

            if (device == null || string.IsNullOrWhiteSpace(device.DeviceNo))
            {
                message = "设备编号不能为空（它就是传感器上报的箱号 BN）";
                return false;
            }

            if (string.IsNullOrWhiteSpace(device.DeviceName))
            {
                message = "设备名称不能为空";
                return false;
            }

            if (device.DeviceTypeId <= 0)
            {
                message = "请选择设备型号";
                return false;
            }

            device.DeviceNo = device.DeviceNo.Trim();

            // 上传频率必须小于在线判定阈值：否则设备刚报完就被判定超时，永远显示离线
            if (device.UploadIntervalSeconds.HasValue && device.UploadIntervalSeconds.Value > 0)
            {
                int onlineThreshold = 120;
                var thresholdRow = _db.SYS_Config.FirstOrDefault(x => x.ConfigKey == "Collect.OnlineThresholdSeconds");
                if (thresholdRow != null && int.TryParse(thresholdRow.ConfigValue, out int parsed) && parsed > 0)
                {
                    onlineThreshold = parsed;
                }

                if (device.UploadIntervalSeconds.Value >= onlineThreshold)
                {
                    message = "上传频率 " + device.UploadIntervalSeconds + " 秒 不能大于等于在线判定阈值 "
                            + onlineThreshold + " 秒，否则设备会被一直判为离线。"
                            + "请先把「参数配置」里的在线判定阈值调大，或者把上传频率改小。";
                    return false;
                }
            }

            bool dup = _db.MON_Device.Any(x => x.DeviceNo == device.DeviceNo && x.Id != device.Id);
            if (dup)
            {
                message = "设备编号「" + device.DeviceNo + "」已存在";
                return false;
            }

            bool isNew = device.Id == 0;

            if (isNew)
            {
                device.CreateTime = DateTime.Now;
                device.OnlineStatus = AppConstants.DeviceOffline;
                _db.MON_Device.Add(device);
                _db.SaveChanges();
            }
            else
            {
                var entity = _db.MON_Device.Find(device.Id);
                if (entity == null)
                {
                    message = "设备不存在";
                    return false;
                }

                entity.DeviceNo = device.DeviceNo;
                entity.DeviceName = device.DeviceName;
                entity.DeviceTypeId = device.DeviceTypeId;
                entity.AreaId = device.AreaId;
                entity.InstallAddress = device.InstallAddress;
                entity.Longitude = device.Longitude;
                entity.Latitude = device.Latitude;
                entity.InstallDate = device.InstallDate;
                entity.UploadIntervalSeconds = device.UploadIntervalSeconds;
                entity.Status = device.Status;
                entity.Remark = device.Remark;
                entity.UpdateTime = DateTime.Now;
                _db.SaveChanges();
            }

            // items 为 null 表示这次不改指标配置（比如只改了个名字）
            if (items != null)
            {
                if (items.Count == 0)
                {
                    message = "请至少勾选一项监测指标";
                    return false;
                }

                var old = _db.MON_Device_Type.Where(x => x.DeviceId == device.Id).ToList();
                if (old.Count > 0) _db.MON_Device_Type.RemoveRange(old);

                int sort = 0;
                foreach (var item in items.GroupBy(x => x.MonTypeId).Select(g => g.First()))
                {
                    if (item.MinValue.HasValue && item.MaxValue.HasValue && item.MinValue > item.MaxValue)
                    {
                        message = "有指标的下限大于上限，请检查";
                        return false;
                    }

                    _db.MON_Device_Type.Add(new MON_Device_Type
                    {
                        DeviceId = device.Id,
                        MonTypeId = item.MonTypeId,
                        MinValue = item.MinValue,
                        MaxValue = item.MaxValue,
                        AlarmEnabled = item.AlarmEnabled,
                        Offset = item.Offset,
                        Sort = sort++
                    });
                }
                _db.SaveChanges();
            }

            message = "保存成功";
            return true;
        }

        public bool DeleteDevice(int id, out string message)
        {
            message = "";

            var device = _db.MON_Device.Find(id);
            if (device == null)
            {
                message = "设备不存在";
                return false;
            }

            bool hasHistory = _db.MON_DataHistory.Any(x => x.DeviceId == id);
            if (hasHistory)
            {
                message = "该设备已有历史数据，删除会导致数据断档。建议改为「停用」";
                return false;
            }

            _db.MON_Data.RemoveRange(_db.MON_Data.Where(x => x.DeviceId == id).ToList());
            _db.MON_Device_Type.RemoveRange(_db.MON_Device_Type.Where(x => x.DeviceId == id).ToList());
            _db.MON_Alarm.RemoveRange(_db.MON_Alarm.Where(x => x.DeviceId == id).ToList());
            _db.MON_Device.Remove(device);
            _db.SaveChanges();

            message = "已删除";
            return true;
        }

        #endregion

        #region 实时数据

        public List<DeviceRealtimeView> GetRealtimeList(DeviceQuery query)
        {
            return _mon.GetDeviceRealtime(query);
        }

        public DeviceRealtimeView GetRealtimeDetail(int deviceId)
        {
            return _mon.GetDeviceRealtimeById(deviceId);
        }

        public OverviewStatView GetOverviewStat()
        {
            return _mon.GetOverviewStat();
        }

        #endregion
    }
}
