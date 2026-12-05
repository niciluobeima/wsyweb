using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Entity;
using System.Data.SqlClient;
using System.Linq;
using MySql.Data.MySqlClient;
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
                    AlarmCount = alarmCounts.ContainsKey(device.Id) ? alarmCounts[device.Id] : 0,
                    UploadIntervalSeconds = device.UploadIntervalSeconds,
                    MeasuredIntervalSeconds = device.MeasuredIntervalSeconds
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
                        IsAlarm = isAlarm,
                        IsManual = data != null && data.IsManual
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
        /// <summary>
        /// 历史数据聚合：按小时或按天求均值/最小/最大/条数。
        ///
        /// 用原生 SQL 而不是 EF 的 GroupBy：EF6 + MySQL 对日期分组翻译不可靠，
        /// DATE_FORMAT 直接写更明确，也便于加索引。
        /// 条数（Cnt）一并返回，现场可以据此判断采样是否完整——某小时只有几条，
        /// 说明那个时段设备掉过线，而不是数据正常。
        /// </summary>
        /// <summary>按筛选条件统计历史行数，导出前用来判断是否会被截断。</summary>
        public int CountHistory(DataQuery query)
        {
            query = query ?? new DataQuery();
            if (query.DeviceId <= 0) return 0;

            var q = Db.MON_DataHistory.AsNoTracking().Where(x => x.DeviceId == query.DeviceId);

            if (query.MonTypeId.HasValue && query.MonTypeId.Value > 0)
                q = q.Where(x => x.MonTypeId == query.MonTypeId.Value);

            if (query.BeginTime.HasValue)
                q = q.Where(x => x.CollectTime >= query.BeginTime.Value);

            if (query.EndTime.HasValue)
                q = q.Where(x => x.CollectTime <= query.EndTime.Value);

            return q.Count();
        }

        public List<DataAggregateView> GetAggregatedHistory(DataQuery query)
        {
            query = query ?? new DataQuery();
            if (query.DeviceId <= 0) return new List<DataAggregateView>();

            string format = query.GroupBy == "day" ? "%Y-%m-%d" : "%Y-%m-%d %H:00";

            string sql = @"
SELECT DATE_FORMAT(h.CollectTime, @Fmt) AS Bucket,
       h.DeviceId, h.MonTypeId,
       IFNULL(t.TypeName, '') AS TypeName,
       IFNULL(t.Unit, '') AS Unit,
       IFNULL(t.DecimalDigits, 1) AS DecimalDigits,
       ROUND(AVG(h.Value), 3) AS AvgValue,
       -- MinValue / MaxValue 是 MySQL 保留字，别名必须加反引号，否则整条 SQL 语法错误
       MIN(h.Value) AS `MinValue`,
       MAX(h.Value) AS `MaxValue`,
       COUNT(1) AS Cnt
FROM MON_DataHistory h
LEFT JOIN MON_Type t ON t.Id = h.MonTypeId
WHERE h.DeviceId = @DeviceId
  AND (@MonTypeId IS NULL OR h.MonTypeId = @MonTypeId)
  AND (@BeginTime IS NULL OR h.CollectTime >= @BeginTime)
  AND (@EndTime IS NULL OR h.CollectTime <= @EndTime)
GROUP BY Bucket, h.DeviceId, h.MonTypeId, t.TypeName, t.Unit, t.DecimalDigits
ORDER BY Bucket DESC, h.MonTypeId";

            return Db.Database.SqlQuery<DataAggregateView>(sql,
                new MySqlParameter("@Fmt", format),
                new MySqlParameter("@DeviceId", query.DeviceId),
                new MySqlParameter("@MonTypeId", (object)query.MonTypeId ?? DBNull.Value),
                new MySqlParameter("@BeginTime", (object)query.BeginTime ?? DBNull.Value),
                new MySqlParameter("@EndTime", (object)query.EndTime ?? DBNull.Value))
                .ToList();
        }

        /// <summary>
        /// 达标率查询。直接读 MON_ComplianceRate（由作业预统计），
        /// 不在页面上现算——现算要扫明细并逐行判阈值，一年数据在页面上是不可接受的。
        /// </summary>
        public List<ComplianceRateView> GetComplianceRates(ComplianceQuery query)
        {
            query = query ?? new ComplianceQuery();
            if (query.DeviceId <= 0) return new List<ComplianceRateView>();

            int periodType = query.PeriodType;
            if (periodType != 1 && periodType != 2 && periodType != 3) periodType = 1;

            // 周期标识的起止用字符串比较（同日/月/年的字典序与时间序一致）
            string fmt = periodType == 3 ? "%Y" : (periodType == 2 ? "%Y-%m" : "%Y-%m-%d");

            string sql = @"
SELECT r.DeviceId, r.MonTypeId, r.PeriodType, r.PeriodKey,
       IFNULL(t.TypeName, '') AS TypeName,
       IFNULL(t.Unit, '') AS Unit,
       IFNULL(t.DecimalDigits, 1) AS DecimalDigits,
       r.TotalCount, r.OkCount
FROM MON_ComplianceRate r
LEFT JOIN MON_Type t ON t.Id = r.MonTypeId
WHERE r.DeviceId = @DeviceId
  AND (@MonTypeId IS NULL OR r.MonTypeId = @MonTypeId)
  AND r.PeriodType = @PeriodType
  AND (@BeginTime IS NULL OR r.PeriodKey >= @BeginTime)
  AND (@EndTime IS NULL OR r.PeriodKey <= @EndTime)
ORDER BY r.PeriodKey DESC, r.MonTypeId";

            return Db.Database.SqlQuery<ComplianceRateView>(sql,
                new MySqlParameter("@DeviceId", query.DeviceId),
                new MySqlParameter("@MonTypeId", (object)query.MonTypeId ?? DBNull.Value),
                new MySqlParameter("@PeriodType", periodType),
                new MySqlParameter("@BeginTime", query.BeginTime.HasValue
                    ? (object)query.BeginTime.Value.ToString(fmt)
                    : DBNull.Value),
                new MySqlParameter("@EndTime", query.EndTime.HasValue
                    ? (object)query.EndTime.Value.ToString(fmt)
                    : DBNull.Value))
                .ToList();
        }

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

            // 严格按用户选择的时间范围导出：从范围起点往后取满上限。
            // 超出上限时由调用方在 Excel 末尾追加「已截断、实际截止到某时」的提示，
            // 不能静默截断，也不能自作主张改成「只导最近的」——那会偏离用户选择的区间。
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

            // 报警推到哪一级了，列表要显示，一次把层级字典查出来做映射
            var levelNames = Db.SYS_AlertLevel.AsNoTracking().ToDictionary(x => x.Id, x => x.LevelName);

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
                    RecoverTime = x.RecoverTime,
                    RecoverValue = x.RecoverValue,
                    PushStatus = x.PushStatus,
                    NotifyLevelName = x.NotifyLevelId.HasValue && levelNames.ContainsKey(x.NotifyLevelId.Value)
                        ? levelNames[x.NotifyLevelId.Value] : "",
                    NotifyTime = x.NotifyTime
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
                    RecoverTime = x.RecoverTime,
                    RecoverValue = x.RecoverValue,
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

        #region 运维日志

        /// <summary>推送日志：按结果和时间范围取最近 N 条，联表带出报警内容与设备名。</summary>
        public List<PushLogView> GetPushLogs(int? status, DateTime begin, int take)
        {
            if (take <= 0 || take > 2000) take = 500;

            var q = from l in Db.MON_PushLog.AsNoTracking()
                    join a in Db.MON_Alarm.AsNoTracking() on l.AlarmId equals a.Id into ga
                    from a in ga.DefaultIfEmpty()
                    join d in Db.MON_Device.AsNoTracking() on a.DeviceId equals d.Id into gd
                    from d in gd.DefaultIfEmpty()
                    where l.CreateTime >= begin
                    select new { l, a, d };

            if (status.HasValue && status.Value > 0)
                q = q.Where(x => x.l.Status == status.Value);

            var rows = q.OrderByDescending(x => x.l.CreateTime).Take(take).ToList();

            var userIds = rows.Where(x => x.l.UserId.HasValue)
                              .Select(x => x.l.UserId.Value).Distinct().ToList();
            var users = Db.SYS_User.AsNoTracking()
                          .Where(x => userIds.Contains(x.Id))
                          .Select(x => new { x.Id, x.UserName, x.RealName })
                          .ToDictionary(x => x.Id);

            return rows.Select(x =>
            {
                string name = "";
                if (x.l.UserId.HasValue && users.ContainsKey(x.l.UserId.Value))
                {
                    var u = users[x.l.UserId.Value];
                    name = string.IsNullOrEmpty(u.RealName) ? u.UserName : u.RealName;
                }

                return new PushLogView
                {
                    Id = x.l.Id,
                    AlarmId = x.l.AlarmId,
                    UserId = x.l.UserId,
                    UserName = name,
                    OpenId = x.l.OpenId,
                    Channel = x.l.Channel,
                    Status = x.l.Status,
                    Message = x.l.Message,
                    CreateTime = x.l.CreateTime,
                    AlarmContent = x.a == null ? "" : x.a.AlarmContent,
                    DeviceName = x.d == null ? "" : x.d.DeviceName
                };
            }).ToList();
        }

        /// <summary>系统里是否已经有账号绑过微信（没有的话推送必然无人可收）。</summary>
        public bool HasMiniBoundUser()
        {
            return Db.SYS_User.AsNoTracking().Any(x => x.OpenId != null && x.OpenId != "");
        }

        /// <summary>数据修改记录：谁在什么时候把哪台设备哪个指标的哪个时间点改成了什么。</summary>
        public List<DataEditLogView> GetDataEditLogs(DateTime begin, int take)
        {
            if (take <= 0 || take > 2000) take = 500;

            var rows = Db.MON_DataEditLog.AsNoTracking()
                         .Where(x => x.EditTime >= begin)
                         .OrderByDescending(x => x.EditTime)
                         .Take(take)
                         .ToList();

            var deviceIds = rows.Select(x => x.DeviceId).Distinct().ToList();
            var devices = Db.MON_Device.AsNoTracking()
                            .Where(x => deviceIds.Contains(x.Id))
                            .Select(x => new { x.Id, x.DeviceName })
                            .ToDictionary(x => x.Id, x => x.DeviceName);

            var typeIds = rows.Select(x => x.MonTypeId).Distinct().ToList();
            var types = Db.MON_Type.AsNoTracking()
                          .Where(x => typeIds.Contains(x.Id))
                          .Select(x => new { x.Id, x.TypeName })
                          .ToDictionary(x => x.Id, x => x.TypeName);

            return rows.Select(x => new DataEditLogView
            {
                Id = x.Id,
                TableName = x.TableName,
                DeviceId = x.DeviceId,
                DeviceName = devices.ContainsKey(x.DeviceId) ? devices[x.DeviceId] : "",
                TypeName = types.ContainsKey(x.MonTypeId) ? types[x.MonTypeId] : "",
                CollectTime = x.CollectTime,
                OldValue = x.OldValue,
                NewValue = x.NewValue,
                EditReason = x.EditReason,
                OperatorName = x.OperatorName,
                OperatorIp = x.OperatorIp,
                EditTime = x.EditTime
            }).ToList();
        }

        #endregion

        #region 在线记录

        /// <summary>
        /// 统计某台设备在指定区间内的在线情况。
        ///
        /// 算法：把区间切成若干「状态段」，每段从某个时间点开始、保持某个状态，
        /// 段长 = 下一个变更点 - 本段起点（最后一段到区间结束）。
        /// 离线段的长度累加就是累计离线时长，跨天的段按天切开，便于画每日在线率。
        ///
        /// 区间开始时的初始状态取「区间前最后一条变更记录」，没有记录就默认在线
        /// （新装的设备不会因为没数据就被算成掉线）。
        /// </summary>
        public OnlineRecordView GetOnlineRecord(int deviceId, DateTime begin, DateTime end)
        {
            if (end <= begin) return null;

            var device = Db.MON_Device.AsNoTracking().FirstOrDefault(x => x.Id == deviceId);
            if (device == null) return null;

            // 区间开始前最后一次状态，用来确定初始状态。
            // 注意必须取整条记录再判 null：只 Select(Status) 的话，没有记录时 FirstOrDefault
            // 返回的是 int 默认值 0，会被误判成「区间开始时是离线」。
            var before = Db.MON_DeviceStatusLog.AsNoTracking()
                           .Where(x => x.DeviceId == deviceId && x.ChangeTime < begin)
                           .OrderByDescending(x => x.ChangeTime)
                           .FirstOrDefault();

            var logs = Db.MON_DeviceStatusLog.AsNoTracking()
                         .Where(x => x.DeviceId == deviceId && x.ChangeTime >= begin && x.ChangeTime <= end)
                         .OrderBy(x => x.ChangeTime)
                         .ToList();

            // 初始状态：
            //   区间前有记录 → 用那条记录的状态
            //   区间内第一条是「离线」→ 说明开始是在线的；是「上线」→ 说明开始是离线的
            //   完全没有记录 → 用设备当前状态兜底（不能默认在线：设备明明离线、页面却显示 100% 在线）
            int initStatus;
            if (before != null) initStatus = before.Status;
            else if (logs.Count > 0) initStatus = logs[0].Status == 0 ? 1 : 0;
            else initStatus = device.OnlineStatus == 1 ? 1 : 0;

            // 统计起点：区间前没有任何记录、区间内第一条又是「上线」时，
            // 上面那条推断会得出"从区间开始就离线"，把空白时段全算成离线。
            // 但那段其实是**压根没有记录**（新接入的设备、或记录被清理过），不是掉线。
            // 所以把起点挪到第一条记录，空白不计入分母。
            DateTime statBegin = begin;
            if (before == null && logs.Count > 0 && logs[0].Status == 1)
            {
                statBegin = logs[0].ChangeTime;
            }

            // 切成状态段：第 0 段从统计起点开始，之后每个变更点起一段
            var segments = new List<StatusSegment>();
            DateTime cursor = statBegin;
            int status = initStatus;

            foreach (var log in logs)
            {
                segments.Add(new StatusSegment { Start = cursor, Status = status });
                cursor = log.ChangeTime;
                status = log.Status;
            }
            segments.Add(new StatusSegment { Start = cursor, Status = status });

            var events = new List<OnlineEventView>();
            var daySeconds = new Dictionary<DateTime, int>();      // 每天在区间内的总秒数
            var dayOffline = new Dictionary<DateTime, int>();      // 每天离线秒数
            var dayOfflineCount = new Dictionary<DateTime, int>(); // 每天掉线次数

            int offlineSeconds = 0;
            int offlineCount = 0;

            for (int i = 0; i < segments.Count; i++)
            {
                var seg = segments[i];
                DateTime segEnd = i + 1 < segments.Count ? segments[i + 1].Start : end;
                if (segEnd <= seg.Start) continue;

                int dur = (int)(segEnd - seg.Start).TotalSeconds;
                if (seg.Status == 0) offlineSeconds += dur;

                // 第 0 段是区间起点的既有状态，不算一次「变更事件」
                if (i > 0)
                {
                    if (seg.Status == 0) offlineCount++;

                    events.Add(new OnlineEventView
                    {
                        Time = seg.Start,
                        Status = seg.Status,
                        DurationSeconds = dur,
                        DurationText = FormatDuration(dur)
                    });

                    if (seg.Status == 0)
                    {
                        DateTime d = seg.Start.Date;
                        if (!dayOfflineCount.ContainsKey(d)) dayOfflineCount[d] = 0;
                        dayOfflineCount[d]++;
                    }
                }

                // 按天分摊，跨天的段切开
                DateTime s = seg.Start;
                while (s < segEnd)
                {
                    DateTime dayEnd = s.Date.AddDays(1);
                    DateTime partEnd = segEnd < dayEnd ? segEnd : dayEnd;
                    int partSec = (int)(partEnd - s).TotalSeconds;

                    DateTime day = s.Date;
                    if (!daySeconds.ContainsKey(day)) { daySeconds[day] = 0; dayOffline[day] = 0; }
                    daySeconds[day] += partSec;
                    if (seg.Status == 0) dayOffline[day] += partSec;

                    s = partEnd;
                }
            }

            int totalSeconds = (int)(end - statBegin).TotalSeconds;
            if (totalSeconds < 0) totalSeconds = 0;

            var daily = new List<OnlineDailyView>();
            foreach (var kv in daySeconds.OrderBy(x => x.Key))
            {
                int total = kv.Value;
                int off = dayOffline.ContainsKey(kv.Key) ? dayOffline[kv.Key] : 0;

                daily.Add(new OnlineDailyView
                {
                    Date = kv.Key.ToString("MM-dd"),
                    OnlineRate = total <= 0 ? 100 : Math.Round((total - off) * 100m / total, 1),
                    OfflineSeconds = off,
                    OfflineCount = dayOfflineCount.ContainsKey(kv.Key) ? dayOfflineCount[kv.Key] : 0
                });
            }

            // 记录与实际状态对不上：最后一条变更说的状态 ≠ 设备当前状态。
            // 正常情况下不会发生（离线由巡检写、上线由采集写）；出现就说明其中一方没跑，
            // 或者状态被外部改过。这种情况不能猜，直接把矛盾摆给用户看。
            MON_DeviceStatusLog lastLog = logs.Count > 0 ? logs[logs.Count - 1] : null;
            bool mismatch = lastLog != null && lastLog.Status != (device.OnlineStatus == 1 ? 1 : 0);

            return new OnlineRecordView
            {
                NoRecords = before == null && logs.Count == 0,
                StatusMismatch = mismatch,
                LastChangeText = lastLog == null
                    ? ""
                    : lastLog.ChangeTime.ToString("MM-dd HH:mm") + (lastLog.Status == 1 ? " 上线" : " 离线"),
                DeviceId = device.Id,
                DeviceName = device.DeviceName,
                BeginTime = begin,
                StatBeginTime = statBegin,
                EndTime = end,
                OnlineRate = totalSeconds <= 0 ? 100 : Math.Round((totalSeconds - offlineSeconds) * 100m / totalSeconds, 1),
                OfflineCount = offlineCount,
                OfflineSeconds = offlineSeconds,
                OfflineText = FormatDuration(offlineSeconds),
                Daily = daily,
                Events = events
            };
        }

        /// <summary>秒数转可读文本：2 小时 14 分 / 29 分 12 秒 / 45 秒</summary>
        private static string FormatDuration(int seconds)
        {
            if (seconds <= 0) return "—";

            int h = seconds / 3600;
            int m = (seconds % 3600) / 60;
            int s = seconds % 60;

            if (h > 0) return m > 0 ? h + " 小时 " + m + " 分" : h + " 小时";
            if (m > 0) return s > 0 && m < 10 ? m + " 分 " + s + " 秒" : m + " 分";
            return s + " 秒";
        }

        /// <summary>
        /// 全部设备的在线汇总（在线率 / 掉线次数 / 累计离线），一台设备一行。
        ///
        /// 只发 3 条 SQL：设备列表、区间内所有状态日志、区间起点前每台设备的最后一状态。
        /// 直接对每台设备调 GetOnlineRecord 的话 26 台就是 78 次查询，页面会明显卡。
        /// </summary>
        public List<DeviceOnlineSummaryView> GetOnlineSummary(DateTime begin, DateTime end, string orderBy)
        {
            var result = new List<DeviceOnlineSummaryView>();
            if (end <= begin) return result;

            var devices = Db.MON_Device.AsNoTracking()
                           .Where(x => x.Status == 1)
                           .OrderBy(x => x.Id)
                           .ToList();
            if (devices.Count == 0) return result;

            var deviceIds = devices.Select(x => x.Id).ToList();

            var areaIds = devices.Where(x => x.AreaId.HasValue).Select(x => x.AreaId.Value).Distinct().ToList();
            var areas = Db.MON_Area.AsNoTracking()
                          .Where(x => areaIds.Contains(x.Id))
                          .ToDictionary(x => x.Id, x => x.AreaName);

            // 区间内所有日志，一次取完再按设备分组（内存分组比 N 次查库快得多）
            var logs = Db.MON_DeviceStatusLog.AsNoTracking()
                         .Where(x => deviceIds.Contains(x.DeviceId) && x.ChangeTime >= begin && x.ChangeTime <= end)
                         .OrderBy(x => x.ChangeTime)
                         .ToList();

            // 区间起点前每台设备的最后一条状态：决定区间开始时是「在线」还是「离线」。
            // EF6 写 GroupBy + FirstOrDefault 会退化成客户端求值（把整表拉下来），
            // 所以这里直接用原生 SQL 让数据库算 MAX(ChangeTime)。
            var beforeRows = Db.Database.SqlQuery<StatusBeforeRow>(
                @"SELECT l.DeviceId AS DeviceId, l.Status AS Status
                  FROM MON_DeviceStatusLog l
                  INNER JOIN (
                      SELECT DeviceId, MAX(ChangeTime) AS MaxTime
                      FROM MON_DeviceStatusLog
                      WHERE ChangeTime < @p0
                      GROUP BY DeviceId
                  ) x ON x.DeviceId = l.DeviceId AND x.MaxTime = l.ChangeTime",
                begin).ToList();

            var beforeMap = new Dictionary<int, int>();
            foreach (var row in beforeRows)
            {
                beforeMap[row.DeviceId] = row.Status;
            }

            foreach (var device in devices)
            {
                var devLogs = logs.Where(x => x.DeviceId == device.Id).ToList();

                bool hasBefore = beforeMap.ContainsKey(device.Id);
                int initStatus;
                if (hasBefore) initStatus = beforeMap[device.Id];
                else if (devLogs.Count > 0) initStatus = devLogs[0].Status == 0 ? 1 : 0;
                else initStatus = device.OnlineStatus == 1 ? 1 : 0;

                // 同 GetOnlineRecord：区间前没记录、区间内第一条是「上线」时，
                // 空白的那些天是"没有记录"，不是"离线"，不能算进分母
                DateTime statBegin = begin;
                if (!hasBefore && devLogs.Count > 0 && devLogs[0].Status == 1)
                {
                    statBegin = devLogs[0].ChangeTime;
                }

                int totalSeconds = (int)(end - statBegin).TotalSeconds;
                if (totalSeconds < 0) totalSeconds = 0;

                // 切成状态段：第 0 段从统计起点开始，之后每个变更点起一段
                var segStarts = new List<DateTime>();
                var segStatus = new List<int>();
                DateTime cursor = statBegin;
                int status = initStatus;

                foreach (var log in devLogs)
                {
                    segStarts.Add(cursor);
                    segStatus.Add(status);
                    cursor = log.ChangeTime;
                    status = log.Status;
                }
                segStarts.Add(cursor);
                segStatus.Add(status);

                int offlineSeconds = 0;
                int offlineCount = 0;
                DateTime? lastOffline = null;

                for (int i = 0; i < segStarts.Count; i++)
                {
                    DateTime segStart = segStarts[i];
                    DateTime segEnd = i + 1 < segStarts.Count ? segStarts[i + 1] : end;
                    if (segEnd <= segStart) continue;

                    int dur = (int)(segEnd - segStart).TotalSeconds;
                    if (segStatus[i] == 0) offlineSeconds += dur;

                    // 第 0 段是区间起点的既有状态，不算一次「掉线事件」
                    if (i > 0 && segStatus[i] == 0)
                    {
                        offlineCount++;
                        lastOffline = segStart;
                    }
                }

                if (offlineSeconds > totalSeconds) offlineSeconds = totalSeconds;

                decimal rate = totalSeconds <= 0
                    ? 0m
                    : Math.Round((decimal)(totalSeconds - offlineSeconds) * 100m / totalSeconds, 1);

                // 一条记录都没有的设备：算出来的数全是「按当前状态硬推」的假数据
                // （离线设备会推成整个区间都在离线 = 168 小时），必须清掉，
                // 页面统一显示「无记录」，不能一边说没记录一边报个离线时长。
                bool noRecords = !hasBefore && devLogs.Count == 0;

                result.Add(new DeviceOnlineSummaryView
                {
                    DeviceId = device.Id,
                    DeviceName = device.DeviceName,
                    DeviceNo = device.DeviceNo,
                    AreaName = device.AreaId.HasValue && areas.ContainsKey(device.AreaId.Value)
                                ? areas[device.AreaId.Value] : "",
                    OnlineStatus = device.OnlineStatus,
                    OnlineRate = noRecords ? 0m : rate,
                    OfflineCount = noRecords ? 0 : offlineCount,
                    OfflineSeconds = noRecords ? 0 : offlineSeconds,
                    OfflineText = noRecords ? "—" : FormatDuration(offlineSeconds),
                    LastOfflineTime = noRecords ? null : lastOffline,
                    StatBeginTime = statBegin,
                    NoRecords = noRecords
                });
            }

            // 两种排序：
            //   rate = 运维视角，无记录的沉底，再按在线率从低到高、掉线次数多的在前
            //   no   = 现场视角，按设备编号升序（编号是字符串，先比长度再比内容，避免 1、10、11、2）
            if (string.Equals(orderBy, "rate", StringComparison.OrdinalIgnoreCase))
            {
                return result
                    .OrderBy(x => x.NoRecords ? 1 : 0)
                    .ThenBy(x => x.OnlineRate)
                    .ThenByDescending(x => x.OfflineCount)
                    .ThenBy(x => x.DeviceId)
                    .ToList();
            }

            return result
                .OrderBy(x => x.DeviceNo == null ? 0 : x.DeviceNo.Length)
                .ThenBy(x => x.DeviceNo, StringComparer.Ordinal)
                .ThenBy(x => x.DeviceId)
                .ToList();
        }

        /// <summary>上面那段原生 SQL 的映射目标，只取两列。</summary>
        public class StatusBeforeRow
        {
            public int DeviceId { get; set; }

            public int Status { get; set; }
        }

        #region 设备指令

        /// <summary>
        /// 后台往设备的「信箱」里塞一条指令，设备下次上报时取走执行。
        ///
        /// 同一台设备只保留一条待取指令：新的会把旧的标成已取消，
        /// 否则设备离线几天再上来，会一次取到一堆互相矛盾的积压指令。
        /// </summary>
        public bool CreateDeviceCommand(int deviceId, string commandType, string payload, int ttlSeconds,
            string reason, int? operatorId, string operatorName, out string message, out long commandId)
        {
            message = "";
            commandId = 0;

            var device = Db.MON_Device.AsNoTracking().FirstOrDefault(x => x.Id == deviceId);
            if (device == null) { message = "设备不存在"; return false; }

            if (string.IsNullOrWhiteSpace(reason))
            {
                message = "必须填写下发原因，便于事后追溯";
                return false;
            }

            if (reason.Trim().Length > 200)
            {
                message = "下发原因不能超过 200 字";
                return false;
            }

            if (ttlSeconds <= 0 || ttlSeconds > 86400)
            {
                message = "有效时长要在 1 秒 ~ 24 小时（86400 秒）之间";
                return false;
            }

            string type = string.IsNullOrWhiteSpace(commandType) ? "setv" : commandType.Trim().ToLowerInvariant();
            if (type != "setv" && type != "clear")
            {
                message = "指令类型只能是 setv 或 clear";
                return false;
            }

            if (type == "setv" && string.IsNullOrWhiteSpace(payload))
            {
                message = "要下发的数值不能为空";
                return false;
            }

            // 旧的待取指令作废，避免积压
            var pending = Db.MON_DeviceCommand
                           .Where(x => x.DeviceId == deviceId && x.Status == 0)
                           .ToList();
            foreach (var old in pending)
            {
                old.Status = 4;
                old.AckResult = "被新指令覆盖";
            }

            var cmd = new MON_DeviceCommand
            {
                DeviceId = deviceId,
                DeviceNo = device.DeviceNo,
                CommandType = type,
                Payload = type == "clear" ? "" : payload.Trim(),
                TtlSeconds = ttlSeconds,
                Status = 0,
                Reason = reason.Trim(),
                OperatorId = operatorId,
                OperatorName = operatorName,
                CreateTime = DateTime.Now
            };

            Db.MON_DeviceCommand.Add(cmd);
            Db.SaveChanges();

            commandId = cmd.Id;

            // 设备离线时指令取不走，这里直接提醒，避免管理员以为已经生效
            if (device.OnlineStatus != 1)
            {
                message = "指令已排队，但设备当前离线，要等它下次上报才会取走执行";
            }
            else
            {
                message = "指令已排队，设备下次上报时报文里会带上这条指令";
            }

            return true;
        }

        /// <summary>指令记录，按时间倒序，后台列表用。</summary>
        public List<MON_DeviceCommand> GetDeviceCommands(int? deviceId, int take)
        {
            var q = Db.MON_DeviceCommand.AsNoTracking().AsQueryable();

            if (deviceId.HasValue && deviceId.Value > 0)
            {
                q = q.Where(x => x.DeviceId == deviceId.Value);
            }

            return q.OrderByDescending(x => x.Id)
                    .Take(take <= 0 ? 50 : take)
                    .ToList();
        }

        #endregion

        private class StatusSegment
        {
            public DateTime Start { get; set; }
            public int Status { get; set; }
        }

        #endregion
    }
}
