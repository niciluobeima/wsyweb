using Dapper;
using Wsy.Api.Data;
using Wsy.Api.Models;

namespace Wsy.Api.Services;

/// <summary>
/// 传感器数据接入处理。
///
/// 一次上报做四件事（同一事务内）：
///   1. MON_Data 做 UPSERT —— 实时表每设备每指标只有一行，每次都更新
///   2. MON_DataHistory 追加一行 —— 按 Collect.SaveIntervalSeconds 抽稀（0 = 每次都存）
///   3. 刷新设备的 LastDataTime / OnlineStatus
///   4. 按该设备该指标配置的阈值判断报警，同一指标在抑制窗口内不重复报
///
/// 传感器 1 秒一报时，把 SaveIntervalSeconds 设成 5 或 10，
/// 实时显示和报警判定照旧按秒走，只有历史表按间隔落一条，数据量同比降一个数量级。
/// 触发报警的那一条无论间隔到没到都会补写历史，保证报警值在历史曲线上能找到。
///
/// 所有配置（设备启用哪些指标、阈值多少）都从库里读，现场改配置不用重启接口。
/// </summary>
public class CollectService
{
    private readonly DbConnectionFactory _db;
    private readonly IConfiguration _config;
    private readonly ILogger<CollectService> _logger;

    /// <summary>各设备各指标上次写历史的时间，用于抽稀。进程内缓存，重启后首包必然写入，无副作用。</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, DateTime> LastSaveMap = new();

    /// <summary>抽稀间隔缓存：每 30 秒从库里刷一次，改配置最多半分钟生效。</summary>
    private static int _saveIntervalCache = -1;
    private static DateTime _saveIntervalCacheTime = DateTime.MinValue;
    private static int _suppressCache = -1;
    private static DateTime _suppressCacheTime = DateTime.MinValue;

    public CollectService(DbConnectionFactory db, IConfiguration config, ILogger<CollectService> logger)
    {
        _db = db;
        _config = config;
        _logger = logger;
    }

    /// <summary>
    /// 处理一批上报数据。外层兜底：建连接、开事务阶段的异常（如数据库连不上）
    /// 也算服务端故障，要让接口回 503 提示设备重试，而不是抛成 500。
    /// </summary>
    public async Task<CollectResult> ProcessAsync(List<BoxDataItem> items)
    {
        try
        {
            return await InnerProcessAsync(items);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "采集数据处理失败（连接或事务阶段）");

            return new CollectResult
            {
                Success = false,
                ServerError = true,
                Message = "处理失败：" + ex.Message
            };
        }
    }

    private async Task<CollectResult> InnerProcessAsync(List<BoxDataItem> items)
    {
        var result = new CollectResult { Success = true };

        if (items == null || items.Count == 0)
        {
            result.Success = false;
            result.Message = "报文为空";
            return result;
        }

        using var conn = _db.Create();
        using var tran = conn.BeginTransaction();

        try
        {
            // 报文里可能有多台设备，按箱号分组处理，配置只查一次
            var deviceNos = items.Select(x => (x.BN ?? "").Trim())
                                 .Where(x => x.Length > 0)
                                 .Distinct()
                                 .ToList();

            if (deviceNos.Count == 0)
            {
                result.Success = false;
                result.Message = "报文缺少箱号 BN";
                tran.Rollback();
                return result;
            }

            var devices = (await conn.QueryAsync<DeviceRow>(
                @"SELECT d.Id, d.DeviceNo, d.DeviceName, d.Status
                  FROM MON_Device d
                  WHERE d.DeviceNo IN @Nos",
                new { Nos = deviceNos }, tran)).ToList();

            var deviceMap = devices.ToDictionary(x => x.DeviceNo, x => x, StringComparer.OrdinalIgnoreCase);

            // 设备已启用的指标配置（含阈值）
            var deviceIds = devices.Select(x => x.Id).ToList();
            var deviceTypes = deviceIds.Count == 0
                ? new List<DeviceTypeRow>()
                : (await conn.QueryAsync<DeviceTypeRow>(
                    @"SELECT dt.DeviceId, dt.MonTypeId, dt.MinValue, dt.MaxValue, dt.AlarmEnabled, dt.Offset,
                             t.TypeCode, t.TypeName, t.Unit, t.DefaultMin, t.DefaultMax, t.DecimalDigits
                      FROM MON_Device_Type dt
                      INNER JOIN MON_Type t ON t.Id = dt.MonTypeId
                      WHERE dt.DeviceId IN @Ids",
                    new { Ids = deviceIds }, tran)).ToList();

            var cfgMap = deviceTypes.ToDictionary(x => (x.DeviceId, x.MonTypeId));

            // 类型字典：编码 → Id，用于把 DT 解析成 MonTypeId
            var types = (await conn.QueryAsync<TypeRow>(
                @"SELECT Id, TypeCode FROM MON_Type", null, tran)).ToList();
            var codeMap = types.ToDictionary(x => x.TypeCode, x => x.Id, StringComparer.OrdinalIgnoreCase);
            var typeIdSet = new HashSet<int>(types.Select(x => x.Id));

            var dtMapping = _config.GetSection("DtMapping").Get<Dictionary<string, string>>()
                            ?? new Dictionary<string, string>();

            // 历史表抽稀间隔（秒）。0 = 每条都存，保持原来的行为
            int saveInterval = await ResolveSaveIntervalAsync(conn, tran);

            // 报警抑制分钟数。优先读 SYS_Config（界面上叫「报警抑制」），
            // 之前只读 appsettings 的 Collect:AlarmSuppressMinutes，导致界面改了不起作用。
            int suppressMinutes = await ResolveSuppressMinutesAsync(conn, tran);
            var now = DateTime.Now;

            foreach (var item in items)
            {
                string bn = (item.BN ?? "").Trim();

                if (!deviceMap.TryGetValue(bn, out var device))
                {
                    result.Ignored++;
                    result.Details.Add($"箱号 {bn} 未登记，已忽略");
                    continue;
                }

                if (device.Status != 1)
                {
                    result.Ignored++;
                    result.Details.Add($"设备 {bn} 已停用，已忽略");
                    continue;
                }

                int? monTypeId = ResolveMonTypeId(item.DT, codeMap, dtMapping, typeIdSet);
                if (monTypeId == null)
                {
                    result.Ignored++;
                    result.Details.Add($"设备 {bn} 的数据类型 {item.DT} 无法识别，已忽略");
                    continue;
                }

                if (!cfgMap.TryGetValue((device.Id, monTypeId.Value), out var cfg))
                {
                    result.Ignored++;
                    result.Details.Add($"设备 {bn} 未启用指标 {item.DT}，已忽略");
                    continue;
                }

                // 补偿值：实际值 = 采集值 + 补偿值，用于传感器校准。
                // 只按设备指标配（补偿是单台传感器的个体误差，不继承监测类型的默认值），
                // 直接改 item.V，后面的实时表、历史表、报警判断就全都用补偿后的值。
                decimal offset = cfg.Offset ?? 0m;
                if (offset != 0m)
                {
                    item.V = item.V + offset;
                }

                DateTime collectTime = item.T ?? now;

                // 1) 实时表 UPSERT
                int affected = await conn.ExecuteAsync(
                    @"UPDATE MON_Data
                      SET Value = @Value, CollectTime = @CollectTime, UpdateTime = GETDATE()
                      WHERE DeviceId = @DeviceId AND MonTypeId = @MonTypeId",
                    new { DeviceId = device.Id, MonTypeId = cfg.MonTypeId, Value = item.V, CollectTime = collectTime },
                    tran);

                if (affected == 0)
                {
                    try
                    {
                        await conn.ExecuteAsync(
                            @"INSERT INTO MON_Data (DeviceId, MonTypeId, Value, CollectTime, UpdateTime)
                              VALUES (@DeviceId, @MonTypeId, @Value, @CollectTime, GETDATE())",
                            new { DeviceId = device.Id, MonTypeId = cfg.MonTypeId, Value = item.V, CollectTime = collectTime },
                            tran);
                    }
                    catch (Microsoft.Data.SqlClient.SqlException)
                    {
                        // 并发下另一条请求刚插进去，改成更新即可
                        await conn.ExecuteAsync(
                            @"UPDATE MON_Data
                              SET Value = @Value, CollectTime = @CollectTime, UpdateTime = GETDATE()
                              WHERE DeviceId = @DeviceId AND MonTypeId = @MonTypeId",
                            new { DeviceId = device.Id, MonTypeId = cfg.MonTypeId, Value = item.V, CollectTime = collectTime },
                            tran);
                    }
                }

                // 2) 历史表追加（按抽稀间隔，报警点另算，见下面的报警判定）
                bool historySaved = false;

                if (ShouldSaveHistory(device.Id, cfg.MonTypeId, saveInterval))
                {
                    await conn.ExecuteAsync(
                        @"INSERT INTO MON_DataHistory (DeviceId, MonTypeId, Value, CollectTime, CreateTime)
                          VALUES (@DeviceId, @MonTypeId, @Value, @CollectTime, GETDATE())",
                        new { DeviceId = device.Id, MonTypeId = cfg.MonTypeId, Value = item.V, CollectTime = collectTime },
                        tran);

                    MarkHistorySaved(device.Id, cfg.MonTypeId);
                    historySaved = true;
                }

                result.Accepted++;

                // 3) 报警判断
                if (cfg.AlarmEnabled)
                {
                    decimal? min = cfg.MinValue ?? cfg.DefaultMin;
                    decimal? max = cfg.MaxValue ?? cfg.DefaultMax;

                    bool overMax = max.HasValue && item.V > max.Value;
                    bool underMin = min.HasValue && item.V < min.Value;

                    if (overMax || underMin)
                    {
                        bool suppressed = await IsSuppressedAsync(conn, tran, device.Id, cfg.MonTypeId, suppressMinutes);
                        if (!suppressed)
                        {
                            string content = BuildAlarmContent(cfg, item.V, min, max, overMax);
                            int level = CalcLevel(item.V, min, max, overMax);

                            await conn.ExecuteAsync(
                                @"INSERT INTO MON_Alarm
                                    (DeviceId, MonTypeId, AlarmValue, MinValue, MaxValue, AlarmLevel,
                                     AlarmContent, AlarmTime, Status, PushStatus)
                                  VALUES (@DeviceId, @MonTypeId, @Value, @MinValue, @MaxValue, @Level,
                                          @Content, @AlarmTime, 0, 0)",
                                new
                                {
                                    DeviceId = device.Id,
                                    MonTypeId = cfg.MonTypeId,
                                    Value = item.V,
                                    MinValue = min,
                                    MaxValue = max,
                                    Level = level,
                                    Content = content,
                                    AlarmTime = collectTime
                                }, tran);

                            result.Alarms++;

                            // 报警点强制补一条历史：抽稀可能正好跳过了这个值，
                            // 补上以后在历史曲线上能找到报警对应的数据点
                            if (!historySaved)
                            {
                                await conn.ExecuteAsync(
                                    @"INSERT INTO MON_DataHistory (DeviceId, MonTypeId, Value, CollectTime, CreateTime)
                                      VALUES (@DeviceId, @MonTypeId, @Value, @CollectTime, GETDATE())",
                                    new { DeviceId = device.Id, MonTypeId = cfg.MonTypeId, Value = item.V, CollectTime = collectTime },
                                    tran);

                                MarkHistorySaved(device.Id, cfg.MonTypeId);
                            }
                        }
                    }
                }
            }

            // 4) 刷新设备在线状态
            if (devices.Count > 0)
            {
                await conn.ExecuteAsync(
                    @"UPDATE MON_Device
                      SET LastDataTime = @Now, OnlineStatus = 1
                      WHERE Id IN @Ids",
                    new { Now = now, Ids = deviceIds }, tran);
            }

            tran.Commit();

            result.Message = $"接收 {result.Accepted} 条，忽略 {result.Ignored} 条，新增报警 {result.Alarms} 条";
            return result;
        }
        catch (Exception ex)
        {
            try { tran.Rollback(); } catch { /* 事务可能已回滚 */ }

            _logger.LogError(ex, "采集数据处理失败");
            result.Success = false;
            result.ServerError = true;   // 让接口返回 503，提示设备可以重试
            result.Message = "处理失败：" + ex.Message;
            return result;
        }
    }

    /// <summary>
    /// 把报文里的 DT 解析成 MON_Type.Id。三种写法都认，按优先级：
    ///   1. 类型编码：temp / humi          —— 语义最明确，优先
    ///   2. 类型 Id：1 / 2                 —— 直接对应「监测类型」里的 Id
    ///   3. 别名映射：DtMapping 配置里的旧编码 → 编码（现场老设备用）
    /// </summary>
    private static int? ResolveMonTypeId(string dt, Dictionary<string, int> codeMap,
                                         Dictionary<string, string> dtMapping, HashSet<int> typeIds)
    {
        if (string.IsNullOrWhiteSpace(dt)) return null;

        string key = dt.Trim();

        // 1) 类型编码
        if (codeMap.TryGetValue(key, out int id)) return id;

        // 2) 直接给类型 Id（必须真实存在，避免把已删类型的编号当有效值）
        if (int.TryParse(key, out int numericId) && typeIds.Contains(numericId)) return numericId;

        // 3) 别名映射
        if (dtMapping.TryGetValue(key, out string code) && codeMap.TryGetValue(code, out int mappedId))
            return mappedId;

        return null;
    }

    /// <summary>
    /// 报警抑制分钟数。优先读 SYS_Config 的 Alarm.SuppressMinutes（参数配置页那一项），
    /// 读不到回落 appsettings 的 Collect:AlarmSuppressMinutes，再没有默认 10 分钟。
    /// 0 表示不抑制。结果缓存 30 秒，避免每条数据都查配置表。
    /// </summary>
    private async Task<int> ResolveSuppressMinutesAsync(System.Data.IDbConnection conn, System.Data.IDbTransaction tran)
    {
        if (_suppressCache >= 0 && (DateTime.UtcNow - _suppressCacheTime).TotalSeconds < 30)
            return _suppressCache;

        int minutes = _config.GetValue<int?>("Collect:AlarmSuppressMinutes") ?? 10;

        try
        {
            string raw = await conn.ExecuteScalarAsync<string>(
                "SELECT ConfigValue FROM SYS_Config WHERE ConfigKey = 'Alarm.SuppressMinutes'",
                null, tran);

            if (int.TryParse(raw, out int value) && value >= 0) minutes = value;
        }
        catch
        {
            // 读不到配置就用 appsettings 或默认值，不能因此中断采集
        }

        _suppressCache = minutes;
        _suppressCacheTime = DateTime.UtcNow;
        return minutes;
    }

    /// <summary>
    /// 历史表抽稀间隔（秒）。优先读 SYS_Config，读不到用 appsettings，再没有就 0（每条都存）。
    /// 结果缓存 30 秒，避免每条数据都查一次配置表。
    /// </summary>
    private async Task<int> ResolveSaveIntervalAsync(System.Data.IDbConnection conn, System.Data.IDbTransaction tran)
    {
        if (_saveIntervalCache >= 0 && (DateTime.UtcNow - _saveIntervalCacheTime).TotalSeconds < 30)
            return _saveIntervalCache;

        int interval = _config.GetValue<int?>("Collect:SaveIntervalSeconds") ?? 0;

        try
        {
            string raw = await conn.ExecuteScalarAsync<string>(
                "SELECT ConfigValue FROM SYS_Config WHERE ConfigKey = 'Collect.SaveIntervalSeconds'",
                null, tran);

            if (int.TryParse(raw, out int value) && value >= 0) interval = value;
        }
        catch
        {
            // 读不到配置就用 appsettings 或默认值，不能因此中断采集
        }

        if (interval < 0) interval = 0;

        _saveIntervalCache = interval;
        _saveIntervalCacheTime = DateTime.UtcNow;

        return interval;
    }

    /// <summary>是否需要为本条数据写历史。interval ≤ 0 表示不抽稀，每条都写。</summary>
    private static bool ShouldSaveHistory(int deviceId, int monTypeId, int interval)
    {
        if (interval <= 0) return true;

        string key = deviceId + "_" + monTypeId;

        if (!LastSaveMap.TryGetValue(key, out DateTime last)) return true;

        return (DateTime.Now - last).TotalSeconds >= interval;
    }

    private static void MarkHistorySaved(int deviceId, int monTypeId)
    {
        LastSaveMap[deviceId + "_" + monTypeId] = DateTime.Now;
    }

    /// <summary>抑制窗口内是否已经报过同设备同指标的报警。</summary>
    private static async Task<bool> IsSuppressedAsync(
        System.Data.IDbConnection conn, System.Data.IDbTransaction tran,
        int deviceId, int monTypeId, int suppressMinutes)
    {
        if (suppressMinutes <= 0) return false;

        int count = await conn.ExecuteScalarAsync<int>(
            @"SELECT COUNT(1) FROM MON_Alarm
              WHERE DeviceId = @DeviceId AND MonTypeId = @MonTypeId
                AND Status = 0
                AND AlarmTime >= DATEADD(MINUTE, -@Minutes, GETDATE())",
            new { DeviceId = deviceId, MonTypeId = monTypeId, Minutes = suppressMinutes }, tran);

        return count > 0;
    }

    /// <summary>
    /// 拼报警描述，例如「温度 32.5 ℃ 超过上限 30.0 ℃」。
    /// 阈值按该指标配置的小数位格式化，否则数据库里的 decimal(18,3)
    /// 会显示成「30.000」，现场看着别扭。
    /// </summary>
    private static string BuildAlarmContent(DeviceTypeRow cfg, decimal value, decimal? min, decimal? max, bool overMax)
    {
        int digits = cfg.DecimalDigits < 0 ? 0 : (cfg.DecimalDigits > 3 ? 3 : cfg.DecimalDigits);
        string unit = string.IsNullOrEmpty(cfg.Unit) ? "" : " " + cfg.Unit;
        string valueText = value.ToString("F" + digits);

        if (overMax)
        {
            string maxText = (max ?? 0m).ToString("F" + digits);
            return $"{cfg.TypeName} {valueText}{unit} 超过上限 {maxText}{unit}";
        }

        string minText = (min ?? 0m).ToString("F" + digits);
        return $"{cfg.TypeName} {valueText}{unit} 低于下限 {minText}{unit}";
    }

    /// <summary>
    /// 报警级别：超出量越大越严重。
    /// 超过阈值 20% 以上算「严重」，其余算「警告」。
    /// </summary>
    private static int CalcLevel(decimal value, decimal? min, decimal? max, bool overMax)
    {
        if (overMax && max.HasValue && max.Value != 0)
        {
            decimal ratio = (value - max.Value) / Math.Abs(max.Value);
            return ratio >= 0.2m ? 3 : 2;
        }

        if (!overMax && min.HasValue && min.Value != 0)
        {
            decimal ratio = (min.Value - value) / Math.Abs(min.Value);
            return ratio >= 0.2m ? 3 : 2;
        }

        return 2;
    }

    #region 内部行模型

    private class DeviceRow
    {
        public int Id { get; set; }
        public string DeviceNo { get; set; }
        public string DeviceName { get; set; }
        public int Status { get; set; }
    }

    private class DeviceTypeRow
    {
        public int DeviceId { get; set; }
        public int MonTypeId { get; set; }
        public decimal? MinValue { get; set; }
        public decimal? MaxValue { get; set; }
        public bool AlarmEnabled { get; set; }

        /// <summary>补偿值：实际值 = 采集值 + 本值</summary>
        public decimal? Offset { get; set; }

        public string TypeCode { get; set; }
        public string TypeName { get; set; }
        public string Unit { get; set; }
        public decimal? DefaultMin { get; set; }
        public decimal? DefaultMax { get; set; }
        public int DecimalDigits { get; set; }
    }

    private class TypeRow
    {
        public int Id { get; set; }
        public string TypeCode { get; set; }
    }

    #endregion
}
