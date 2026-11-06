using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Entity;
using System.Data.SqlClient;
using System.Linq;
using Wsy.Common.DtoModel;
using Wsy.Common.Result;
using Wsy.Domain.Entitys.Monitor;
using Wsy.Infrastructure.DBUtility;

namespace Wsy.Infrastructure.Repositories.Monitor
{
    /// <summary>
    /// 监测业务数据访问：设备、实时数据、历史数据、报警。
    /// 复杂查询都写成一次性拉取后在内存组装，避免 N+1 查询把数据库打满。
    /// </summary>
    public class MonRepository : EFBaseRepository<MON_Device>
    {
        public MonRepository(WsyContext context) : base(context)
        {
        }

        #region 设备

        /// <summary>设备分页列表。</summary>
        public PagedResult<DeviceListView> GetDevices(DeviceQuery query)
        {
            query = query ?? new DeviceQuery();

            var devices = Db.MON_Device.AsNoTracking().AsQueryable();

            if (query.AreaId.HasValue && query.AreaId.Value > 0)
                devices = devices.Where(x => x.AreaId == query.AreaId.Value);

            if (query.DeviceTypeId.HasValue && query.DeviceTypeId.Value > 0)
                devices = devices.Where(x => x.DeviceTypeId == query.DeviceTypeId.Value);

            if (query.OnlineStatus.HasValue)
                devices = devices.Where(x => x.OnlineStatus == query.OnlineStatus.Value);

            if (query.Status.HasValue)
                devices = devices.Where(x => x.Status == query.Status.Value);

            if (!string.IsNullOrWhiteSpace(query.Keyword))
            {
                string kw = query.Keyword.Trim();
                devices = devices.Where(x => x.DeviceName.Contains(kw)
                                          || x.DeviceNo.Contains(kw)
                                          || x.InstallAddress.Contains(kw));
            }

            int total = devices.Count();

            var pageDevices = devices
                .OrderBy(x => x.Id)
                .Skip(query.Skip)
                .Take(query.PageSize)
                .ToList();

            var deviceIds = pageDevices.Select(x => x.Id).ToList();

            // 区域字典
            var areaIds = pageDevices.Where(x => x.AreaId.HasValue).Select(x => x.AreaId.Value).Distinct().ToList();
            var areas = Db.MON_Area.AsNoTracking()
                          .Where(x => areaIds.Contains(x.Id))
                          .ToDictionary(x => x.Id, x => x.AreaName);

            // 型号字典
            var typeIds = pageDevices.Select(x => x.DeviceTypeId).Distinct().ToList();
            var deviceTypes = Db.MON_DeviceType.AsNoTracking()
                                .Where(x => typeIds.Contains(x.Id))
                                .ToDictionary(x => x.Id, x => x.TypeName);

            // 每台设备启用的指标名摘要
            var typeNameMap = GetDeviceTypeNameSummary(deviceIds);

            var items = pageDevices.Select(d => new DeviceListView
            {
                Id = d.Id,
                DeviceNo = d.DeviceNo,
                DeviceName = d.DeviceName,
                DeviceTypeName = deviceTypes.ContainsKey(d.DeviceTypeId) ? deviceTypes[d.DeviceTypeId] : "",
                AreaName = d.AreaId.HasValue && areas.ContainsKey(d.AreaId.Value) ? areas[d.AreaId.Value] : "",
                InstallAddress = d.InstallAddress,
                Status = d.Status,
                OnlineStatus = d.OnlineStatus,
                LastDataTime = d.LastDataTime,
                InstallDate = d.InstallDate,
                TypeNames = typeNameMap.ContainsKey(d.Id) ? typeNameMap[d.Id] : "",
                Remark = d.Remark
            }).ToList();

            return new PagedResult<DeviceListView>(items, total, query.PageIndex, query.PageSize);
        }

        /// <summary>设备 Id → 「温度、湿度、PM2.5」这样的指标摘要。</summary>
        private Dictionary<int, string> GetDeviceTypeNameSummary(List<int> deviceIds)
        {
            var result = new Dictionary<int, string>();
            if (deviceIds.Count == 0) return result;

            var rows = (from dt in Db.MON_Device_Type.AsNoTracking()
                        join t in Db.MON_Type.AsNoTracking() on dt.MonTypeId equals t.Id
                        where deviceIds.Contains(dt.DeviceId)
                        orderby dt.Sort, t.Sort
                        select new { dt.DeviceId, t.TypeName })
                       .ToList();

            foreach (var group in rows.GroupBy(x => x.DeviceId))
            {
                result[group.Key] = string.Join("、", group.Select(x => x.TypeName));
            }
            return result;
        }

        /// <summary>取某型号支持的监测类型（建设备时勾选用）。</summary>
        public List<MON_Type> GetTypesByDeviceType(int deviceTypeId)
        {
            var typeIds = Db.MON_DeviceType_Type.AsNoTracking()
                            .Where(x => x.DeviceTypeId == deviceTypeId)
                            .OrderBy(x => x.Sort)
                            .Select(x => x.MonTypeId)
                            .ToList();

            if (typeIds.Count == 0) return new List<MON_Type>();

            var list = Db.MON_Type.AsNoTracking()
                         .Where(x => typeIds.Contains(x.Id) && x.Status == 1)
                         .ToList();

            // 保持关联表里的顺序
            return typeIds.Select(id => list.FirstOrDefault(x => x.Id == id))
                          .Where(x => x != null)
                          .ToList();
        }

        /// <summary>取设备已启用的指标配置（含阈值）。</summary>
        public List<MON_Device_Type> GetDeviceTypes(int deviceId)
        {
            return Db.MON_Device_Type.AsNoTracking()
                     .Where(x => x.DeviceId == deviceId)
                     .OrderBy(x => x.Sort)
                     .ToList();
        }

        /// <summary>按设备 Id 取实时卡片（单台）。</summary>
        public DeviceRealtimeView GetDeviceRealtimeById(int deviceId)
        {
            var list = GetDeviceRealtime(new DeviceQuery { PageIndex = 1, PageSize = 5000 });
            return list.FirstOrDefault(x => x.DeviceId == deviceId);
        }

        /// <summary>
        /// 实时数据列表：一次把设备、指标配置、最新值、未处理报警数全查出来再组装。
        /// 无论多少台设备都只有 5 条 SQL。
        /// </summary>
        public List<DeviceRealtimeView> GetDeviceRealtime(DeviceQuery query)
        {
            query = query ?? new DeviceQuery();

            var devices = Db.MON_Device.AsNoTracking().Where(x => x.Status == 1);

            if (query.AreaId.HasValue && query.AreaId.Value > 0)
                devices = devices.Where(x => x.AreaId == query.AreaId.Value);

            if (query.DeviceTypeId.HasValue && query.DeviceTypeId.Value > 0)
                devices = devices.Where(x => x.DeviceTypeId == query.DeviceTypeId.Value);

            if (query.OnlineStatus.HasValue)
                devices = devices.Where(x => x.OnlineStatus == query.OnlineStatus.Value);

            if (!string.IsNullOrWhiteSpace(query.Keyword))
            {
                string kw = query.Keyword.Trim();
                devices = devices.Where(x => x.DeviceName.Contains(kw) || x.DeviceNo.Contains(kw));
            }

            var deviceList = devices.OrderBy(x => x.Id).Take(500).ToList();
            if (deviceList.Count == 0) return new List<DeviceRealtimeView>();

            var deviceIds = deviceList.Select(x => x.Id).ToList();

            // 1) 设备的指标配置
            var deviceTypes = Db.MON_Device_Type.AsNoTracking()
                                .Where(x => deviceIds.Contains(x.DeviceId))
                                .OrderBy(x => x.Sort)
                                .ToList();

            var monTypeIds = deviceTypes.Select(x => x.MonTypeId).Distinct().ToList();
            var monTypes = Db.MON_Type.AsNoTracking()
                             .Where(x => monTypeIds.Contains(x.Id))
                             .ToDictionary(x => x.Id);

            // 2) 最新值
            var dataList = Db.MON_Data.AsNoTracking()
                             .Where(x => deviceIds.Contains(x.DeviceId))
                             .ToList();
            var dataMap = dataList.ToDictionary(x => x.DeviceId + "_" + x.MonTypeId);

            // 3) 未处理报警计数
            var alarmCounts = Db.MON_Alarm.AsNoTracking()
                                .Where(x => deviceIds.Contains(x.DeviceId) && x.Status == 0)
                                .GroupBy(x => x.DeviceId)
                                .Select(g => new { DeviceId = g.Key, Count = g.Count() })
                                .ToDictionary(x => x.DeviceId, x => x.Count);

            // 4) 区域 / 型号名称
            var areaIds = deviceList.Where(x => x.AreaId.HasValue).Select(x => x.AreaId.Value).Distinct().ToList();
            var areas = Db.MON_Area.AsNoTracking().Where(x => areaIds.Contains(x.Id)).ToDictionary(x => x.Id, x => x.AreaName);

            var typeIds = deviceList.Select(x => x.DeviceTypeId).Distinct().ToList();
            var devTypeNames = Db.MON_DeviceType.AsNoTracking().Where(x => typeIds.Contains(x.Id)).ToDictionary(x => x.Id, x => x.TypeName);

            var result = new List<DeviceRealtimeView>(deviceList.Count);

            foreach (var device in deviceList)
            {
                var view = new DeviceRealtimeView
                {
                    DeviceId = device.Id,
                    DeviceNo = device.DeviceNo,
                    DeviceName = device.DeviceName,
                    AreaName = device.AreaId.HasValue && areas.ContainsKey(device.AreaId.Value) ? areas[device.AreaId.Value] : "",
                    DeviceTypeName = devTypeNames.ContainsKey(device.DeviceTypeId) ? devTypeNames[device.DeviceTypeId] : "",
                    InstallAddress = device.InstallAddress,
                    OnlineStatus = device.OnlineStatus,
                    LastDataTime = device.LastDataTime,
                    AlarmCount = alarmCounts.ContainsKey(device.Id) ? alarmCounts[device.Id] : 0
                };

                foreach (var cfg in deviceTypes.Where(x => x.DeviceId == device.Id))
                {
                    MON_Type type;
                    if (!monTypes.TryGetValue(cfg.MonTypeId, out type)) continue;

                    MON_Data data;
                    dataMap.TryGetValue(device.Id + "_" + cfg.MonTypeId, out data);

                    decimal? min = cfg.MinValue ?? type.DefaultMin;
                    decimal? max = cfg.MaxValue ?? type.DefaultMax;

                    bool isAlarm = false;
                    if (data != null)
                    {
                        if (min.HasValue && data.Value < min.Value) isAlarm = true;
                        if (max.HasValue && data.Value > max.Value) isAlarm = true;
                    }

                    view.Items.Add(new RealtimeItemView
                    {
                        MonTypeId = type.Id,
                        TypeName = type.TypeName,
                        Unit = type.Unit,
                        DecimalDigits = type.DecimalDigits,
                        Icon = type.Icon,
                        Value = data == null ? (decimal?)null : data.Value,
                        CollectTime = data == null ? (DateTime?)null : data.CollectTime,
                        MinValue = min,
                        MaxValue = max,
                        IsAlarm = isAlarm
                    });
                }

                result.Add(view);
            }

            return result;
        }

        #endregion

        #region 历史数据

        /// <summary>历史数据分页。</summary>
        public PagedResult<DataHistoryView> GetHistory(DataQuery query)
        {
            query = query ?? new DataQuery();

            var q = Db.MON_DataHistory.AsNoTracking().Where(x => x.DeviceId == query.DeviceId);

            if (query.MonTypeId.HasValue && query.MonTypeId.Value > 0)
                q = q.Where(x => x.MonTypeId == query.MonTypeId.Value);

            if (query.BeginTime.HasValue)
                q = q.Where(x => x.CollectTime >= query.BeginTime.Value);

            if (query.EndTime.HasValue)
                q = q.Where(x => x.CollectTime <= query.EndTime.Value);

            int total = q.Count();

            var rows = q.OrderByDescending(x => x.CollectTime)
                        .Skip(query.Skip)
                        .Take(query.PageSize)
                        .ToList();

            var device = Db.MON_Device.AsNoTracking().FirstOrDefault(x => x.Id == query.DeviceId);
            string deviceName = device == null ? "" : device.DeviceName;

            var typeIds = rows.Select(x => x.MonTypeId).Distinct().ToList();
            var types = Db.MON_Type.AsNoTracking().Where(x => typeIds.Contains(x.Id)).ToDictionary(x => x.Id);

            var items = rows.Select(x =>
            {
                MON_Type t;
                types.TryGetValue(x.MonTypeId, out t);
                return new DataHistoryView
                {
                    Id = x.Id,
                    DeviceId = x.DeviceId,
                    DeviceName = deviceName,
                    TypeName = t == null ? "" : t.TypeName,
                    Unit = t == null ? "" : t.Unit,
                    DecimalDigits = t == null ? 1 : t.DecimalDigits,
                    Value = x.Value,
                    CollectTime = x.CollectTime
                };
            }).ToList();

            return new PagedResult<DataHistoryView>(items, total, query.PageIndex, query.PageSize);
        }

        /// <summary>
        /// 导出用：按与分页相同的筛选条件取历史明细，不分页、时间正序（Excel 里从早到晚好读）。
        /// maxRows 封顶防止一次拉爆内存，由调用方给合理上限。
        /// </summary>
        public List<DataHistoryView> GetHistoryForExport(DataQuery query, int maxRows)
        {
            query = query ?? new DataQuery();
            if (maxRows <= 0) maxRows = 50000;

            var q = Db.MON_DataHistory.AsNoTracking().Where(x => x.DeviceId == query.DeviceId);

            if (query.MonTypeId.HasValue && query.MonTypeId.Value > 0)
                q = q.Where(x => x.MonTypeId == query.MonTypeId.Value);

            if (query.BeginTime.HasValue)
                q = q.Where(x => x.CollectTime >= query.BeginTime.Value);

            if (query.EndTime.HasValue)
                q = q.Where(x => x.CollectTime <= query.EndTime.Value);

            var rows = q.OrderBy(x => x.CollectTime)
                        .ThenBy(x => x.MonTypeId)
                        .Take(maxRows)
                        .ToList();

            var device = Db.MON_Device.AsNoTracking().FirstOrDefault(x => x.Id == query.DeviceId);
            string deviceName = device == null ? "" : device.DeviceName;

            var typeIds = rows.Select(x => x.MonTypeId).Distinct().ToList();
            var types = Db.MON_Type.AsNoTracking().Where(x => typeIds.Contains(x.Id)).ToDictionary(x => x.Id);

            return rows.Select(x =>
            {
                MON_Type t;
                types.TryGetValue(x.MonTypeId, out t);
                return new DataHistoryView
                {
                    Id = x.Id,
                    DeviceId = x.DeviceId,
                    DeviceName = deviceName,
                    TypeName = t == null ? "" : t.TypeName,
                    Unit = t == null ? "" : t.Unit,
                    DecimalDigits = t == null ? 1 : t.DecimalDigits,
                    Value = x.Value,
                    CollectTime = x.CollectTime
                };
            }).ToList();
        }

        #endregion

        #region 报警

        /// <summary>报警分页列表。</summary>
        public PagedResult<AlarmListView> GetAlarms(AlarmQuery query)
        {
            query = query ?? new AlarmQuery();

            var q = Db.MON_Alarm.AsNoTracking().AsQueryable();

            if (query.DeviceId.HasValue && query.DeviceId.Value > 0)
                q = q.Where(x => x.DeviceId == query.DeviceId.Value);

            if (query.MonTypeId.HasValue && query.MonTypeId.Value > 0)
                q = q.Where(x => x.MonTypeId == query.MonTypeId.Value);

            if (query.Status.HasValue)
                q = q.Where(x => x.Status == query.Status.Value);

            if (query.AlarmLevel.HasValue && query.AlarmLevel.Value > 0)
                q = q.Where(x => x.AlarmLevel == query.AlarmLevel.Value);

            if (query.BeginTime.HasValue)
                q = q.Where(x => x.AlarmTime >= query.BeginTime.Value);

            if (query.EndTime.HasValue)
                q = q.Where(x => x.AlarmTime <= query.EndTime.Value);

            int total = q.Count();

            var rows = q.OrderByDescending(x => x.AlarmTime)
                        .Skip(query.Skip)
                        .Take(query.PageSize)
                        .ToList();

            var deviceIds = rows.Select(x => x.DeviceId).Distinct().ToList();
            var devices = Db.MON_Device.AsNoTracking()
                            .Where(x => deviceIds.Contains(x.Id))
                            .Select(x => new { x.Id, x.DeviceName, x.DeviceNo, x.AreaId })
                            .ToList()
                            .ToDictionary(x => x.Id);

            var areaIds = devices.Values.Where(x => x.AreaId.HasValue).Select(x => x.AreaId.Value).Distinct().ToList();
            var areas = Db.MON_Area.AsNoTracking().Where(x => areaIds.Contains(x.Id)).ToDictionary(x => x.Id, x => x.AreaName);

            var typeIds = rows.Select(x => x.MonTypeId).Distinct().ToList();
            var types = Db.MON_Type.AsNoTracking().Where(x => typeIds.Contains(x.Id)).ToDictionary(x => x.Id);

            var items = rows.Select(x =>
            {
                var dev = devices.ContainsKey(x.DeviceId) ? devices[x.DeviceId] : null;
                MON_Type t;
                types.TryGetValue(x.MonTypeId, out t);

                return new AlarmListView
                {
                    Id = x.Id,
                    DeviceId = x.DeviceId,
                    DeviceName = dev == null ? "" : dev.DeviceName,
                    DeviceNo = dev == null ? "" : dev.DeviceNo,
                    AreaName = dev != null && dev.AreaId.HasValue && areas.ContainsKey(dev.AreaId.Value) ? areas[dev.AreaId.Value] : "",
                    TypeName = t == null ? "" : t.TypeName,
                    Unit = t == null ? "" : t.Unit,
                    AlarmValue = x.AlarmValue,
                    MinValue = x.MinValue,
                    MaxValue = x.MaxValue,
                    AlarmLevel = x.AlarmLevel,
                    AlarmContent = x.AlarmContent,
                    AlarmTime = x.AlarmTime,
                    Status = x.Status,
                    HandleUserName = x.HandleUserName,
                    HandleTime = x.HandleTime,
                    HandleRemark = x.HandleRemark,
                    PushStatus = x.PushStatus
                };
            }).ToList();

            return new PagedResult<AlarmListView>(items, total, query.PageIndex, query.PageSize);
        }

        /// <summary>
        /// 导出用：按与分页相同的筛选条件取报警记录，不分页、时间倒序（与页面一致）。
        /// maxRows 封顶防止一次拉爆内存，由调用方给合理上限。
        /// </summary>
        public List<AlarmListView> GetAlarmsForExport(AlarmQuery query, int maxRows)
        {
            query = query ?? new AlarmQuery();
            if (maxRows <= 0) maxRows = 50000;

            var q = Db.MON_Alarm.AsNoTracking().AsQueryable();

            if (query.DeviceId.HasValue && query.DeviceId.Value > 0)
                q = q.Where(x => x.DeviceId == query.DeviceId.Value);

            if (query.MonTypeId.HasValue && query.MonTypeId.Value > 0)
                q = q.Where(x => x.MonTypeId == query.MonTypeId.Value);

            if (query.Status.HasValue)
                q = q.Where(x => x.Status == query.Status.Value);

            if (query.AlarmLevel.HasValue && query.AlarmLevel.Value > 0)
                q = q.Where(x => x.AlarmLevel == query.AlarmLevel.Value);

            if (query.BeginTime.HasValue)
                q = q.Where(x => x.AlarmTime >= query.BeginTime.Value);

            if (query.EndTime.HasValue)
                q = q.Where(x => x.AlarmTime <= query.EndTime.Value);

            var rows = q.OrderByDescending(x => x.AlarmTime)
                        .Take(maxRows)
                        .ToList();

            var deviceIds = rows.Select(x => x.DeviceId).Distinct().ToList();
            var devices = Db.MON_Device.AsNoTracking()
                            .Where(x => deviceIds.Contains(x.Id))
                            .Select(x => new { x.Id, x.DeviceName, x.DeviceNo, x.AreaId })
                            .ToList()
                            .ToDictionary(x => x.Id);

            var areaIds = devices.Values.Where(x => x.AreaId.HasValue).Select(x => x.AreaId.Value).Distinct().ToList();
            var areas = Db.MON_Area.AsNoTracking().Where(x => areaIds.Contains(x.Id)).ToDictionary(x => x.Id, x => x.AreaName);

            var typeIds = rows.Select(x => x.MonTypeId).Distinct().ToList();
            var types = Db.MON_Type.AsNoTracking().Where(x => typeIds.Contains(x.Id)).ToDictionary(x => x.Id);

            return rows.Select(x =>
            {
                var dev = devices.ContainsKey(x.DeviceId) ? devices[x.DeviceId] : null;
                MON_Type t;
                types.TryGetValue(x.MonTypeId, out t);

                return new AlarmListView
                {
                    Id = x.Id,
                    DeviceId = x.DeviceId,
                    DeviceName = dev == null ? "" : dev.DeviceName,
                    DeviceNo = dev == null ? "" : dev.DeviceNo,
                    AreaName = dev != null && dev.AreaId.HasValue && areas.ContainsKey(dev.AreaId.Value) ? areas[dev.AreaId.Value] : "",
                    TypeName = t == null ? "" : t.TypeName,
                    Unit = t == null ? "" : t.Unit,
                    AlarmValue = x.AlarmValue,
                    MinValue = x.MinValue,
                    MaxValue = x.MaxValue,
                    AlarmLevel = x.AlarmLevel,
                    AlarmContent = x.AlarmContent,
                    AlarmTime = x.AlarmTime,
                    Status = x.Status,
                    HandleUserName = x.HandleUserName,
                    HandleTime = x.HandleTime,
                    HandleRemark = x.HandleRemark,
                    PushStatus = x.PushStatus
                };
            }).ToList();
        }

        /// <summary>未处理报警条数，用于顶部红点。</summary>
        public int GetUnhandledAlarmCount()
        {
            return Db.MON_Alarm.AsNoTracking().Count(x => x.Status == 0);
        }

        #endregion

        #region 概览统计

        /// <summary>首页概览数据：设备数、在线数、今日报警数、未处理数。</summary>
        public OverviewStatView GetOverviewStat()
        {
            var today = DateTime.Today;

            return new OverviewStatView
            {
                DeviceTotal = Db.MON_Device.AsNoTracking().Count(x => x.Status == 1),
                DeviceOnline = Db.MON_Device.AsNoTracking().Count(x => x.Status == 1 && x.OnlineStatus == 1),
                AlarmToday = Db.MON_Alarm.AsNoTracking().Count(x => x.AlarmTime >= today),
                AlarmUnhandled = Db.MON_Alarm.AsNoTracking().Count(x => x.Status == 0),
                TypeTotal = Db.MON_Type.AsNoTracking().Count(x => x.Status == 1),
                AreaTotal = Db.MON_Area.AsNoTracking().Count(x => x.Status == 1)
            };
        }

        #endregion
    }
}
