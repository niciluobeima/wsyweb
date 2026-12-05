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

        
        /// <summary>
        /// 小程序订阅用户。关联 SYS_User 是为了让运维看到"是谁"，
        /// 光看 openid 根本对不上人。
        /// </summary>
        public List<SubscriberView> GetSubscribers(string keyword)
        {
            var q = from sub in _db.MON_Subscriber.AsNoTracking()
                    join u in _db.SYS_User.AsNoTracking() on sub.UserId equals u.Id into g
                    from u in g.DefaultIfEmpty()
                    select new SubscriberView
                    {
                        Id = sub.Id,
                        UserId = sub.UserId,
                        UserName = u == null ? null : u.UserName,
                        RealName = u == null ? null : u.RealName,
                        Phone = u == null ? null : u.Phone,
                        OpenId = sub.OpenId,
                        TemplateId = sub.TemplateId,
                        RemainCount = sub.RemainCount,
                        UpdateTime = sub.UpdateTime
                    };

            if (!string.IsNullOrWhiteSpace(keyword))
            {
                keyword = keyword.Trim();
                q = q.Where(x => x.UserName.Contains(keyword)
                              || x.RealName.Contains(keyword)
                              || x.Phone.Contains(keyword));
            }

            return q.OrderByDescending(x => x.UpdateTime).ToList();
        }

        /// <summary>
        /// 解除订阅。只删订阅记录，不动用户账号 —— 用户还能正常登录小程序，
        /// 只是不再收推送。
        /// </summary>
        public bool DeleteSubscriber(int id, out string message)
        {
            message = "";

            var entity = _db.MON_Subscriber.Find(id);
            if (entity == null)
            {
                message = "订阅记录不存在";
                return false;
            }

            _db.MON_Subscriber.Remove(entity);
            _db.SaveChanges();

            message = "已解除订阅";
            return true;
        }

        /// <summary>
        /// 各任务心跳。SYS_JobHeartbeat 没有建 EF 实体（表很小、只读），直接用原生 SQL。
        /// 没跑过的任务不会出现在结果里 —— 首页据此显示「未运行」。
        /// </summary>
        public List<TaskHeartbeatView> GetHeartbeats()
        {
            return _db.Database.SqlQuery<TaskHeartbeatView>(
                @"SELECT TaskName,
                         LastRunTime,
                         IntervalSeconds,
                         LastSuccess,
                         IFNULL(`Message`, '') AS `Message`
                  FROM SYS_JobHeartbeat").ToList();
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

            // 上报周期是软件（上位机）给设备设的值，允许人工填。
            // 但要提醒一句：设定值 ≥ 在线判定阈值时，设备刚报完就会被判离线。
            // 这里只提示不拦，避免现场为了改个名字被卡住。
            string thresholdTip = "";
            if (device.UploadIntervalSeconds.HasValue && device.UploadIntervalSeconds.Value > 0)
            {
                int onlineThreshold = GetOnlineThresholdSeconds();
                if (device.UploadIntervalSeconds.Value * 2 >= onlineThreshold)
                {
                    thresholdTip = "。注意：上报周期 " + device.UploadIntervalSeconds.Value
                                 + " 秒偏长，在线判定阈值只有 " + onlineThreshold
                                 + " 秒，设备容易被判离线，建议把阈值调到周期的一倍以上";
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
                // 设定的上报周期由软件（上位机）保存；实测周期是采集服务自己算的，不能被表单覆盖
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

            message = "保存成功" + thresholdTip;
            return true;
        }

        /// <summary>在线判定阈值（秒），参数配置里可改，默认 15。</summary>
        private int GetOnlineThresholdSeconds()
        {
            var row = _db.SYS_Config.FirstOrDefault(x => x.ConfigKey == "Collect.OnlineThresholdSeconds");
            if (row != null && int.TryParse(row.ConfigValue, out int parsed) && parsed > 0) return parsed;
            return 15;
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

        /// <summary>
        /// 批量改阈值。只 UPDATE 命中的行，不走 SaveDevice 那套「先删后建」——
        /// 后者会把 Sort 和未勾选的指标一起重建，改个上限不该动这些。
        /// </summary>
        public BatchThresholdResult BatchSetThreshold(BatchThresholdInput input)
        {
            var result = new BatchThresholdResult();

            if (input == null || input.DeviceIds == null || input.DeviceIds.Length == 0)
            {
                result.Message = "请先勾选要修改的设备";
                return result;
            }

            if (input.MonTypeId <= 0)
            {
                result.Message = "请选择要修改的监测指标";
                return result;
            }

            bool anyValue = input.MinValue.HasValue || input.MaxValue.HasValue
                         || input.Offset.HasValue || input.AlarmEnabled.HasValue;
            if (!anyValue)
            {
                result.Message = "下限、上限、补偿、报警开关至少要填一项，否则没有可改的内容";
                return result;
            }

            if (input.MinValue.HasValue && input.MaxValue.HasValue && input.MinValue > input.MaxValue)
            {
                result.Message = "下限不能大于上限";
                return result;
            }

            int[] ids = input.DeviceIds.Where(x => x > 0).Distinct().ToArray();
            if (ids.Length == 0)
            {
                result.Message = "请先勾选要修改的设备";
                return result;
            }

            MON_Type type = _db.MON_Type.AsNoTracking().FirstOrDefault(x => x.Id == input.MonTypeId);
            if (type == null)
            {
                result.Message = "监测指标不存在";
                return result;
            }

            var cfgs = _db.MON_Device_Type
                          .Where(x => ids.Contains(x.DeviceId) && x.MonTypeId == input.MonTypeId)
                          .ToList();

            foreach (var cfg in cfgs)
            {
                if (input.MinValue.HasValue) cfg.MinValue = input.MinValue.Value;
                if (input.MaxValue.HasValue) cfg.MaxValue = input.MaxValue.Value;
                if (input.Offset.HasValue) cfg.Offset = input.Offset.Value;
                if (input.AlarmEnabled.HasValue) cfg.AlarmEnabled = input.AlarmEnabled.Value;
            }

            if (cfgs.Count > 0) _db.SaveChanges();

            // 没启用的设备单独列出来，别让人以为「提交成功了」就全都改了
            var hitIds = new HashSet<int>(cfgs.Select(x => x.DeviceId));
            var devices = _db.MON_Device.AsNoTracking()
                                        .Where(x => ids.Contains(x.Id))
                                        .Select(x => new { x.Id, x.DeviceNo })
                                        .ToList();

            foreach (var d in devices)
            {
                if (!hitIds.Contains(d.Id)) result.Skipped.Add(d.DeviceNo);
            }

            result.Success = true;
            result.Updated = cfgs.Count;
            result.Message = cfgs.Count == 0
                ? "勾选的设备都没有启用「" + type.TypeName + "」，没有可改的数据"
                : "已更新 " + cfgs.Count + " 台设备的「" + type.TypeName + "」配置"
                  + (result.Skipped.Count > 0 ? "，" + result.Skipped.Count + " 台未启用该指标已跳过" : "");

            return result;
        }

        /// <summary>
        /// 导出用的平铺行。一个「设备+指标」一行；没配指标的设备给一行空指标，
        /// 这样导出来的表能直接看出哪台设备漏配了。
        /// </summary>
        public List<DeviceConfigRow> GetDeviceConfigRows(DeviceQuery query)
        {
            if (query == null) query = new DeviceQuery();

            var q = _db.MON_Device.AsNoTracking().AsQueryable();

            if (query.AreaId.HasValue && query.AreaId.Value > 0)
                q = q.Where(x => x.AreaId == query.AreaId.Value);

            if (query.DeviceTypeId.HasValue && query.DeviceTypeId.Value > 0)
                q = q.Where(x => x.DeviceTypeId == query.DeviceTypeId.Value);

            if (query.OnlineStatus.HasValue)
                q = q.Where(x => x.OnlineStatus == query.OnlineStatus.Value);

            if (query.Status.HasValue)
                q = q.Where(x => x.Status == query.Status.Value);

            if (!string.IsNullOrWhiteSpace(query.Keyword))
            {
                string k = query.Keyword.Trim();
                q = q.Where(x => x.DeviceName.Contains(k) || x.DeviceNo.Contains(k) || x.InstallAddress.Contains(k));
            }

            var devices = q.OrderBy(x => x.DeviceNo).ToList();
            if (devices.Count == 0) return new List<DeviceConfigRow>();

            var deviceIds = devices.Select(x => x.Id).ToList();

            var cfgs = _db.MON_Device_Type.AsNoTracking()
                          .Where(x => deviceIds.Contains(x.DeviceId))
                          .OrderBy(x => x.Sort)
                          .ToList();

            var types = _db.MON_Type.AsNoTracking().ToDictionary(x => x.Id, x => x);
            var deviceTypeNames = _db.MON_DeviceType.AsNoTracking().ToDictionary(x => x.Id, x => x.TypeName);
            var areaNames = _db.MON_Area.AsNoTracking().ToDictionary(x => x.Id, x => x.AreaName);

            var rows = new List<DeviceConfigRow>();
            int rowNo = 2;   // 表头占第 1 行

            foreach (var d in devices)
            {
                string typeName = deviceTypeNames.ContainsKey(d.DeviceTypeId) ? deviceTypeNames[d.DeviceTypeId] : "";
                string areaName = d.AreaId.HasValue && areaNames.ContainsKey(d.AreaId.Value)
                    ? areaNames[d.AreaId.Value] : "";

                var mine = cfgs.Where(x => x.DeviceId == d.Id).ToList();

                if (mine.Count == 0)
                {
                    rows.Add(new DeviceConfigRow
                    {
                        RowNo = rowNo++,
                        DeviceNo = d.DeviceNo,
                        DeviceName = d.DeviceName,
                        DeviceTypeName = typeName,
                        AreaName = areaName,
                        InstallAddress = d.InstallAddress,
                        UploadIntervalSeconds = d.UploadIntervalSeconds,
                        Status = d.Status
                    });
                    continue;
                }

                foreach (var cfg in mine)
                {
                    MON_Type t;
                    types.TryGetValue(cfg.MonTypeId, out t);

                    rows.Add(new DeviceConfigRow
                    {
                        RowNo = rowNo++,
                        DeviceNo = d.DeviceNo,
                        DeviceName = d.DeviceName,
                        DeviceTypeName = typeName,
                        AreaName = areaName,
                        InstallAddress = d.InstallAddress,
                        TypeCode = t == null ? "" : t.TypeCode,
                        TypeName = t == null ? "" : t.TypeName,
                        MinValue = cfg.MinValue,
                        MaxValue = cfg.MaxValue,
                        Offset = cfg.Offset,
                        AlarmEnabled = cfg.AlarmEnabled,
                        UploadIntervalSeconds = d.UploadIntervalSeconds,
                        Status = d.Status
                    });
                }
            }

            return rows;
        }

        /// <summary>
        /// 导入设备与指标配置。
        ///
        /// 两段式：先把所有行校验完，有任何一条错误就整份不写库（返回逐行原因）；
        /// 全部合法才在一个事务里写。半截导入比不导更难收拾。
        ///
        /// 匹配规则：
        ///   · 设备按「设备编号」匹配，与采集端上报的 BN 是同一个值，天然唯一
        ///   · 指标优先按「指标编码」匹配，没编码再按名称；编码是字典的唯一键，改名不影响导入
        ///   · 已存在的设备/指标：留空的单元格视为「不改」，不会把已有值清掉
        /// </summary>
        public ImportDeviceResult ImportDeviceConfig(List<DeviceConfigRow> rows)
        {
            var result = new ImportDeviceResult();

            if (rows == null || rows.Count == 0)
            {
                result.Message = "文件里没有数据行";
                return result;
            }

            // 超过这个行数基本是选错了文件，保护一下内存
            const int maxRows = 20000;
            if (rows.Count > maxRows)
            {
                result.Message = "单次最多导入 " + maxRows + " 行，当前 " + rows.Count + " 行";
                return result;
            }

            // ---- 字典预加载 ----
            var types = _db.MON_Type.AsNoTracking().ToList();
            var typeByCode = new Dictionary<string, MON_Type>(StringComparer.OrdinalIgnoreCase);
            var typeByName = new Dictionary<string, MON_Type>(StringComparer.OrdinalIgnoreCase);
            foreach (var t in types)
            {
                if (!string.IsNullOrWhiteSpace(t.TypeCode) && !typeByCode.ContainsKey(t.TypeCode.Trim()))
                    typeByCode[t.TypeCode.Trim()] = t;

                if (!string.IsNullOrWhiteSpace(t.TypeName) && !typeByName.ContainsKey(t.TypeName.Trim()))
                    typeByName[t.TypeName.Trim()] = t;
            }

            var deviceTypes = _db.MON_DeviceType.AsNoTracking().ToList();
            var dtByName = new Dictionary<string, MON_DeviceType>(StringComparer.OrdinalIgnoreCase);
            foreach (var dt in deviceTypes)
            {
                if (!string.IsNullOrWhiteSpace(dt.TypeName) && !dtByName.ContainsKey(dt.TypeName.Trim()))
                    dtByName[dt.TypeName.Trim()] = dt;
            }

            var areas = _db.MON_Area.AsNoTracking().ToList();
            var areaByName = new Dictionary<string, MON_Area>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in areas)
            {
                if (!string.IsNullOrWhiteSpace(a.AreaName) && !areaByName.ContainsKey(a.AreaName.Trim()))
                    areaByName[a.AreaName.Trim()] = a;
            }

            // 型号支持的指标（型号 Id -> 指标 Id），用来拦「型号根本测不了这项」
            var dtTypePairs = _db.MON_DeviceType_Type.AsNoTracking()
                                  .Select(x => new { x.DeviceTypeId, x.MonTypeId })
                                  .ToList();
            var dtTypeSet = new HashSet<string>(dtTypePairs.Select(x => x.DeviceTypeId + "_" + x.MonTypeId));

            var allDevices = _db.MON_Device.ToList();
            var deviceByNo = new Dictionary<string, MON_Device>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in allDevices)
            {
                if (!string.IsNullOrWhiteSpace(d.DeviceNo) && !deviceByNo.ContainsKey(d.DeviceNo.Trim()))
                    deviceByNo[d.DeviceNo.Trim()] = d;
            }

            // ---- 第一段：全量校验 ----
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var parsed = new List<ParsedImportRow>();

            // 文件里「将要新建」的设备：设备编号 → 第一行带的设备信息。
            // 同一台设备的多行指标只有第一行填型号/名称，后续行靠它继承。
            var fileNewDevices = new Dictionary<string, DeviceConfigRow>(StringComparer.OrdinalIgnoreCase);

            foreach (var row in rows)
            {
                string deviceNo = (row.DeviceNo ?? "").Trim();
                string prefix = "第 " + (row.RowNo > 0 ? row.RowNo : 0) + " 行：";

                if (string.IsNullOrEmpty(deviceNo))
                {
                    result.Errors.Add(prefix + "设备编号不能为空");
                    continue;
                }

                MON_Device exist;
                deviceByNo.TryGetValue(deviceNo, out exist);

                // 同一份表里，一台设备的多行指标只有第一行写设备信息，
                // 后面的行继承第一行——否则第二行会被当成「新设备没填型号」误判。
                DeviceConfigRow declared;
                fileNewDevices.TryGetValue(deviceNo, out declared);

                string dtName = (row.DeviceTypeName ?? "").Trim();
                if (dtName.Length == 0 && declared != null) dtName = (declared.DeviceTypeName ?? "").Trim();

                string deviceNameForCheck = row.DeviceName;
                if (string.IsNullOrWhiteSpace(deviceNameForCheck) && declared != null)
                    deviceNameForCheck = declared.DeviceName;

                // 型号：新建设备必须有；已有设备留空表示不改
                MON_DeviceType deviceType = null;
                if (!string.IsNullOrEmpty(dtName))
                {
                    if (!dtByName.TryGetValue(dtName, out deviceType))
                    {
                        result.Errors.Add(prefix + "设备型号「" + dtName + "」不存在");
                        continue;
                    }
                }
                else if (exist == null)
                {
                    result.Errors.Add(prefix + "新设备必须填「设备型号」");
                    continue;
                }

                if (exist == null && string.IsNullOrWhiteSpace(deviceNameForCheck))
                {
                    result.Errors.Add(prefix + "新设备必须填「设备名称」");
                    continue;
                }

                // 名称/型号是从前面行继承来的，回填到本行，写入时才能拿到值
                if (exist == null)
                {
                    if (string.IsNullOrWhiteSpace(row.DeviceName)) row.DeviceName = deviceNameForCheck;
                    if (string.IsNullOrWhiteSpace(row.DeviceTypeName)) row.DeviceTypeName = dtName;
                }

                if (row.MinValue.HasValue && row.MaxValue.HasValue && row.MinValue > row.MaxValue)
                {
                    result.Errors.Add(prefix + "下限大于上限");
                    continue;
                }

                if (row.UploadIntervalSeconds.HasValue && row.UploadIntervalSeconds.Value <= 0)
                {
                    result.Errors.Add(prefix + "上报周期必须是大于 0 的整数（秒）");
                    continue;
                }

                if (row.Status.HasValue && row.Status.Value != 0 && row.Status.Value != 1)
                {
                    result.Errors.Add(prefix + "设备状态只能填 1（启用）或 0（停用）");
                    continue;
                }

                // 指标：整行都不填表示只维护设备信息
                string typeCode = (row.TypeCode ?? "").Trim();
                string typeName = (row.TypeName ?? "").Trim();
                MON_Type type = null;

                if (!string.IsNullOrEmpty(typeCode))
                {
                    if (!typeByCode.TryGetValue(typeCode, out type))
                    {
                        result.Errors.Add(prefix + "指标编码「" + typeCode + "」不存在");
                        continue;
                    }
                }
                else if (!string.IsNullOrEmpty(typeName))
                {
                    if (!typeByName.TryGetValue(typeName, out type))
                    {
                        result.Errors.Add(prefix + "指标名称「" + typeName + "」不存在");
                        continue;
                    }
                }

                // 型号得测得了这项指标，否则采上来的数据也进不去
                if (type != null)
                {
                    int typeDeviceTypeId = deviceType != null
                        ? deviceType.Id
                        : (exist != null ? exist.DeviceTypeId : 0);

                    if (typeDeviceTypeId > 0 && !dtTypeSet.Contains(typeDeviceTypeId + "_" + type.Id))
                    {
                        string dtLabel = deviceType != null
                            ? deviceType.TypeName
                            : DeviceTypeNameById(deviceTypes, typeDeviceTypeId);

                        result.Errors.Add(prefix + "型号「" + dtLabel + "」没有启用指标「" + type.TypeName + "」");
                        continue;
                    }

                    string key = deviceNo + "|" + type.Id;
                    if (!seen.Add(key))
                    {
                        result.Errors.Add(prefix + "设备 " + deviceNo + " 的「" + type.TypeName + "」在同一份表里出现了多次");
                        continue;
                    }
                }

                // 区域：给了就要求存在，避免拼错后静默落空
                MON_Area area = null;
                string areaName = (row.AreaName ?? "").Trim();
                if (!string.IsNullOrEmpty(areaName) && !areaByName.TryGetValue(areaName, out area))
                {
                    result.Errors.Add(prefix + "区域「" + areaName + "」不存在");
                    continue;
                }

                parsed.Add(new ParsedImportRow
                {
                    Row = row,
                    DeviceNo = deviceNo,
                    ExistDevice = exist,
                    DeviceType = deviceType,
                    Type = type,
                    Area = area
                });

                // 新设备首次出现时登记设备信息，后续行继承
                if (exist == null && !fileNewDevices.ContainsKey(deviceNo))
                {
                    fileNewDevices[deviceNo] = new DeviceConfigRow
                    {
                        DeviceTypeName = dtName,
                        DeviceName = deviceNameForCheck
                    };
                }
            }

            if (result.Errors.Count > 0)
            {
                result.Success = false;

                // 只回前 30 条，避免一份烂文件把页面撑爆
                if (result.Errors.Count > 30)
                {
                    int total = result.Errors.Count;
                    result.Errors = result.Errors.Take(30).ToList();
                    result.Errors.Add("……另有 " + (total - 30) + " 条错误未列出");
                }

                result.Message = "有 " + parsed.Count + " 行可以导入，但存在 " + result.Errors.Count
                               + " 处问题，已整份取消，没有写入任何数据";
                return result;
            }

            // ---- 第二段：事务写入 ----
            using (var tran = _db.Database.BeginTransaction())
            {
                try
                {
                    var touchedDeviceNos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                    // 本次新建的设备：同一台设备的多行指标要落到同一个实体上，
                    // 否则第二行因为 ExistDevice 是 null，会再建一台同编号设备（唯一键会直接报错）。
                    var createdDevices = new Dictionary<string, MON_Device>(StringComparer.OrdinalIgnoreCase);

                    foreach (var item in parsed)
                    {
                        var row = item.Row;
                        var device = item.ExistDevice;

                        if (device == null && createdDevices.ContainsKey(item.DeviceNo))
                        {
                            device = createdDevices[item.DeviceNo];
                        }

                        if (device == null)
                        {
                            device = new MON_Device
                            {
                                DeviceNo = item.DeviceNo,
                                DeviceName = (row.DeviceName ?? "").Trim(),
                                DeviceTypeId = item.DeviceType.Id,
                                AreaId = item.Area != null ? (int?)item.Area.Id : null,
                                InstallAddress = TrimOrNull(row.InstallAddress),
                                UploadIntervalSeconds = row.UploadIntervalSeconds,
                                Status = row.Status.HasValue ? row.Status.Value : AppConstants.StatusEnabled,
                                OnlineStatus = AppConstants.DeviceOffline,
                                CreateTime = DateTime.Now
                            };

                            _db.MON_Device.Add(device);
                            _db.SaveChanges();   // 先落库拿到 Id，下面的指标配置要用

                            createdDevices[item.DeviceNo] = device;
                            touchedDeviceNos.Add(item.DeviceNo);   // 同一台设备的后续行不再计入「更新」
                            result.DeviceCreated++;
                        }
                        else
                        {
                            bool changed = false;

                            if (!string.IsNullOrWhiteSpace(row.DeviceName))
                            {
                                device.DeviceName = row.DeviceName.Trim();
                                changed = true;
                            }

                            if (item.DeviceType != null && device.DeviceTypeId != item.DeviceType.Id)
                            {
                                device.DeviceTypeId = item.DeviceType.Id;
                                changed = true;
                            }

                            if (item.Area != null)
                            {
                                device.AreaId = item.Area.Id;
                                changed = true;
                            }

                            if (row.InstallAddress != null)
                            {
                                device.InstallAddress = TrimOrNull(row.InstallAddress);
                                changed = true;
                            }

                            if (row.UploadIntervalSeconds.HasValue)
                            {
                                device.UploadIntervalSeconds = row.UploadIntervalSeconds.Value;
                                changed = true;
                            }

                            if (row.Status.HasValue)
                            {
                                device.Status = row.Status.Value;
                                changed = true;
                            }

                            // 同一台设备有多行（温湿度两行），只算一次「更新了一台」
                            if (changed && touchedDeviceNos.Add(item.DeviceNo))
                            {
                                device.UpdateTime = DateTime.Now;
                                result.DeviceUpdated++;
                            }
                        }

                        if (item.Type == null) continue;

                        var cfg = _db.MON_Device_Type
                                     .FirstOrDefault(x => x.DeviceId == device.Id && x.MonTypeId == item.Type.Id);

                        if (cfg == null)
                        {
                            int sort = _db.MON_Device_Type.Count(x => x.DeviceId == device.Id);
                            cfg = new MON_Device_Type
                            {
                                DeviceId = device.Id,
                                MonTypeId = item.Type.Id,
                                AlarmEnabled = row.AlarmEnabled.HasValue ? row.AlarmEnabled.Value : true,
                                Sort = sort
                            };
                            _db.MON_Device_Type.Add(cfg);
                        }
                        else if (row.AlarmEnabled.HasValue)
                        {
                            cfg.AlarmEnabled = row.AlarmEnabled.Value;
                        }

                        if (row.MinValue.HasValue) cfg.MinValue = row.MinValue.Value;
                        if (row.MaxValue.HasValue) cfg.MaxValue = row.MaxValue.Value;
                        if (row.Offset.HasValue) cfg.Offset = row.Offset.Value;

                        result.ConfigRows++;
                    }

                    _db.SaveChanges();
                    tran.Commit();
                }
                catch (Exception ex)
                {
                    tran.Rollback();

                    result.Success = false;
                    result.DeviceCreated = 0;
                    result.DeviceUpdated = 0;
                    result.ConfigRows = 0;
                    result.Message = "写入失败，已整体回滚：" + ex.Message;
                    return result;
                }
            }

            result.Success = true;
            result.Message = "导入完成：新建 " + result.DeviceCreated + " 台，更新 " + result.DeviceUpdated
                           + " 台，写入指标配置 " + result.ConfigRows + " 行";
            return result;
        }

        /// <summary>导入过程中的中间行，全部校验通过后才进事务。</summary>
        private class ParsedImportRow
        {
            public DeviceConfigRow Row { get; set; }

            public string DeviceNo { get; set; }

            public MON_Device ExistDevice { get; set; }

            public MON_DeviceType DeviceType { get; set; }

            public MON_Type Type { get; set; }

            public MON_Area Area { get; set; }
        }

        private static string TrimOrNull(string value)
        {
            if (value == null) return null;
            string trimmed = value.Trim();
            return trimmed.Length == 0 ? null : trimmed;
        }

        private static string DeviceTypeNameById(List<MON_DeviceType> list, int id)
        {
            var hit = list.FirstOrDefault(x => x.Id == id);
            return hit == null ? ("Id=" + id) : hit.TypeName;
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

        public List<PushLogView> GetPushLogs(int? status, DateTime begin, int take)
        {
            return _mon.GetPushLogs(status, begin, take);
        }

        public bool HasMiniBoundUser()
        {
            return _mon.HasMiniBoundUser();
        }

        public OnlineRecordView GetOnlineRecord(int deviceId, DateTime begin, DateTime end)
        {
            return _mon.GetOnlineRecord(deviceId, begin, end);
        }

        public List<DeviceOnlineSummaryView> GetOnlineSummary(DateTime begin, DateTime end, string orderBy)
        {
            return _mon.GetOnlineSummary(begin, end, orderBy);
        }

        public bool CreateDeviceCommand(int deviceId, string commandType, string payload, int ttlSeconds,
            string reason, int? operatorId, string operatorName,
            out string message, out long commandId)
        {
            return _mon.CreateDeviceCommand(deviceId, commandType, payload, ttlSeconds,
                reason, operatorId, operatorName, out message, out commandId);
        }

        public List<MON_DeviceCommand> GetDeviceCommands(int? deviceId, int take)
        {
            return _mon.GetDeviceCommands(deviceId, take);
        }

        public OverviewStatView GetOverviewStat()
        {
            return _mon.GetOverviewStat();
        }

        #endregion
    }
}
