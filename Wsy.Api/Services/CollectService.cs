using Dapper;
using MySql.Data.MySqlClient;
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

    /// <summary>
    /// 每个设备「当前批次」的起始时间。
    /// 温湿度是分两个包发来的（间隔 1~2 秒），如果各按各的到达时间入库，
    /// 库里就是两个不同的时间点，导出宽表、历史表格、曲线都归并不了，
    /// 表现成「一行只有温度、下一行只有湿度」。这里把同一批的包统一到同一个时间。
    /// 进程内缓存，重启后重新开始（只会影响重启后那一个批次，可忽略）。
    /// </summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, DateTime> BatchAnchor = new();

    /// <summary>每台设备上一条报文的到达时间，用于自适应收缩批次窗口（见 ResolveBatchTime）。</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, DateTime> BatchLastArrival = new();

    /// <summary>
    /// 设备时间的容差（天）。超过这个偏差就认为设备时钟不可信（RTC 电池耗尽后典型表现是
    /// 归零到 2000 年），改用服务器接收时间入库。
    /// 取 365 天：断网补传最多也就几十天，不会误伤；而时钟归零的偏差是二十年。
    /// </summary>
    private const int DeviceTimeToleranceDays = 365;

    /// <summary>
    /// 数据时间落后当前时间超过这么多分钟，就当作「断网补传」处理：只入库，不报警也不推送。
    /// 理由：补传的是几天前甚至更早的越界值，报出来没有意义；而且设备联网后一次涌进几十条，
    /// 会把报警列表和微信推送刷爆。2 分钟足以覆盖正常的网络抖动与重传，又不会误伤实时数据。
    /// </summary>
    private const int BackfillNoAlarmMinutes = 2;

    /// <summary>
    /// 设备既没有实测上报周期、也没人填设定周期时，人工改的读数保持多久（秒）。
    /// 正常情况用实测周期（MeasuredIntervalSeconds），其次用设定周期（UploadIntervalSeconds），
    /// 两个都没有才用这个兜底值。
    /// </summary>
    private const int DefaultManualKeepSeconds = 60;

    /// <summary>
    /// 两次上报间隔小于这个秒数，视为同一次上报里的多个指标（同一设备的温度、湿度是分两个包发来的），
    /// 不计入周期统计。现场上报周期不会这么短，5 秒既能滤掉同批次，也保证人工值至少能顶 5 秒。
    /// </summary>
    private const int BeatMinGapSeconds = 5;

    /// <summary>
    /// 两次上报间隔超过这个秒数，说明中间断过（设备掉电、断网、或者有人手工补发历史数据），
    /// 这段间隔不代表设备真实的上报节奏，不能计入样本——否则离线两小时回来报一次，
    /// 周期就被"测"成两小时，人工值跟着顶两小时。
    /// </summary>
    private const int BeatMaxGapSeconds = 300;

    /// <summary>
    /// 有样本和没样本的区别很大：只有一个样本时中位数就是它自己，一次偶然的长间隔
    /// 就能把周期定死。攒够 3 个再写，宁可晚几秒也不要写一个错的。
    /// </summary>
    private const int BeatMinSamples = 3;

    /// <summary>
    /// 上报节奏统计。上传频率由上位机设定，软件这边不需要人工填，
    /// 直接按设备相邻两次上报的时间差分自动测算，取最近几次的中位数抗抖动。
    /// </summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, DeviceBeat> BeatMap
        = new System.Collections.Concurrent.ConcurrentDictionary<int, DeviceBeat>();

    private class DeviceBeat
    {
        /// <summary>上一条报文的时间</summary>
        public DateTime LastReportTime = DateTime.MinValue;

        /// <summary>最近几次测算出的上报间隔（秒）</summary>
        public readonly List<int> Intervals = new List<int>();
    }

    /// <summary>
    /// 记一次上报，返回测算出的上传频率（秒）。返回 0 表示样本还不够。
    /// </summary>
    /// <summary>
    /// 把一条数据的时间戳对齐到「当前批次」。
    ///
    /// 背景：固件把温湿度分两个包发，两个包装的时间戳能差几百毫秒（设备采集不是原子的），
    /// 固件侧没法保证同批同时间戳。而 CollectTime 是 DATETIME（只到秒），
    /// 一旦跨秒就变成两个时间点，导出宽表、历史表格、曲线全都归并不了。
    /// 所以入库前要在这里把同批的对齐。
    ///
    /// 参数用两个时间：
    ///   rawTime     —— 数据自己的时间（设备给的 T，没有则用到达时间）。**锚点比较用它**，
    ///                  这样断网补传的乱序数据也能正确分批——它们之间本来就隔着一个上报周期。
    ///   arrivalTime —— 服务器收到的时刻。只用来做「自适应收缩」判断发送节奏。
    ///
    /// 窗口：实测上报周期的 1/2，最多 5 秒、最少 0.3 秒；还没测出周期时用 2.5 秒。
    /// </summary>
    private static DateTime ResolveBatchTime(int deviceId, DateTime rawTime, DateTime arrivalTime, int? measuredIntervalSeconds, bool hasDeviceTime)
    {
        double window = 2.5;

        if (measuredIntervalSeconds.HasValue && measuredIntervalSeconds.Value > 0)
        {
            window = Math.Min(5.0, measuredIntervalSeconds.Value / 2.0);
            if (window < 0.3) window = 0.3;
        }

        // 自适应收缩：窗口不能远大于「上一次的到达间隔」，否则高频上报会被挤成一坨。
        // 例：设备 1 秒一包、周期测不出来（间隔 <5 秒不计入统计）时，
        // 固定 2.5 秒窗口会把 t=0/1/2 三个包全并到 t=0，数据密度掉到 1/3。
        // 用「上次间隔 × 1.5」封顶后，1 秒间隔 → 窗口 1.5 秒，正好两个包一组、下一个包另起一批。
        //
        // 只在**设备没给时间戳**时启用：有 T 的情况下到达间隔不可信（补传几十条、
        // 或两个包装连着发），一收缩就会把同批的温湿度拆成两批 —— 这正是要修的问题。
        if (!hasDeviceTime && BatchLastArrival.TryGetValue(deviceId, out DateTime lastArrival))
        {
            double gap = (arrivalTime - lastArrival).TotalSeconds;
            if (gap > 0)
            {
                window = Math.Min(window, Math.Max(0.3, gap * 1.5));
            }
        }

        DateTime result;

        if (BatchAnchor.TryGetValue(deviceId, out DateTime anchor))
        {
            double diff = (rawTime - anchor).TotalSeconds;

            // 正负两个方向都允许：先到湿度、后到温度也算同一批
            if (Math.Abs(diff) <= window)
            {
                result = anchor;   // 同一批的后续包，沿用批次起点
                BatchLastArrival[deviceId] = arrivalTime;
                return result;
            }
        }

        BatchAnchor[deviceId] = rawTime;   // 新批次
        BatchLastArrival[deviceId] = arrivalTime;
        return rawTime;
    }

    private static int RecordBeat(int deviceId, DateTime now)
    {
        var beat = BeatMap.GetOrAdd(deviceId, _ => new DeviceBeat());

        lock (beat)
        {
            int measured = 0;

            if (beat.LastReportTime != DateTime.MinValue)
            {
                int gap = (int)Math.Round((now - beat.LastReportTime).TotalSeconds);

                if (gap > BeatMaxGapSeconds)
                {
                    // 中间断过：这段间隔不是真实节奏，连同旧样本一起丢掉重新攒，
                    // 免得离线恢复、补发历史数据把周期带偏
                    beat.Intervals.Clear();
                }
                else if (gap >= BeatMinGapSeconds)
                {
                    beat.Intervals.Add(gap);
                    if (beat.Intervals.Count > 5) beat.Intervals.RemoveAt(0);

                    // 样本不够就返回 0（调用方不写库），等攒够再给值
                    if (beat.Intervals.Count >= BeatMinSamples)
                    {
                        var sorted = beat.Intervals.OrderBy(x => x).ToList();
                        measured = sorted[sorted.Count / 2];   // 中位数，避免偶发丢包把周期拉长
                    }
                }
            }

            beat.LastReportTime = now;
            return measured;
        }
    }

    /// <summary>测出来的值和库里差得多才写库，不然每个包都 UPDATE 一次没意义。</summary>
    private static bool ShouldUpdateInterval(int? current, int measured)
    {
        if (!current.HasValue || current.Value <= 0) return true;
        return Math.Abs(measured - current.Value) * 100 / current.Value >= 20;
    }

    /// <summary>抽稀间隔缓存：每 30 秒从库里刷一次，改配置最多半分钟生效。</summary>
    private static int _saveIntervalCache = -1;
    private static DateTime _saveIntervalCacheTime = DateTime.MinValue;
    private static int _suppressCache = -1;
    private static DateTime _suppressCacheTime = DateTime.MinValue;
    private static int _recoverCountCache = -1;
    private static DateTime _recoverCountCacheTime = DateTime.MinValue;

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
            var result = await InnerProcessAsync(items);

            // 心跳：证明接口不仅在跑，而且真的在收数据。
            // 内部有 10 秒节流，1 秒一报也不会给库增加压力。
            HeartbeatWriter.Touch(_db, true);

            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "采集数据处理失败（连接或事务阶段）");

            // 失败也留心跳：后台能直接看到「采集接口 最近一次失败 + 原因」，
            // 不用去翻日志文件。
            HeartbeatWriter.Touch(_db, false, ex.Message);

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
                @"SELECT d.Id, d.DeviceNo, d.DeviceName, d.Status, d.OnlineStatus,
                         d.UploadIntervalSeconds, d.MeasuredIntervalSeconds
                  FROM MON_Device d
                  WHERE d.DeviceNo IN @Nos",
                new { Nos = deviceNos }, tran)).ToList();

            var deviceMap = devices.ToDictionary(x => x.DeviceNo, x => x, StringComparer.OrdinalIgnoreCase);

            // 设备已启用的指标配置（含阈值）
            var deviceIds = devices.Select(x => x.Id).ToList();
            var deviceTypes = deviceIds.Count == 0
                ? new List<DeviceTypeRow>()
                : (await conn.QueryAsync<DeviceTypeRow>(
                    @"SELECT dt.DeviceId, dt.MonTypeId, dt.MinValue, dt.MaxValue, dt.AlarmEnabled, dt.OffsetValue AS Offset,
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

            // 自动恢复：连续多少次正常读数后置「已恢复」。0 = 关闭，退回纯人工确认
            int recoverCount = await ResolveRecoverNormalCountAsync(conn, tran);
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

                // 设备时间要过一道合理性校验：RTC 靠纽扣电池维持，电池耗尽后上电会归零
                // （常见是 2000-01-01 或 1970），这种时间照收会把数据全堆到 2000 年，
                // 按时间范围根本查不到，等于丢数据。差得离谱就丢掉 T，退回用到达时间。
                DateTime? deviceTime = item.T;
                if (deviceTime.HasValue
                    && Math.Abs((deviceTime.Value - now).TotalDays) > DeviceTimeToleranceDays)
                {
                    deviceTime = null;
                }

                // 有 T 用 T，没 T 用到达时间；两种都要过批次对齐 —— 固件两个包的时间戳会差几百毫秒
                DateTime rawTime = deviceTime ?? now;
                DateTime collectTime = ResolveBatchTime(device.Id, rawTime, now, device.MeasuredIntervalSeconds, deviceTime.HasValue);

                // 0) 先记一次上报节奏，自动测算这台设备的上传频率。
                //    上报周期是上位机设的，软件不去猜也不让人填，用实际到达间隔反推，
                //    这样上位机把周期从 60 秒改成 10 秒，这里下一两个包就跟上了。
                int measured = RecordBeat(device.Id, now);
                if (measured > 0 && ShouldUpdateInterval(device.MeasuredIntervalSeconds, measured))
                {
                    await conn.ExecuteAsync(
                        "UPDATE MON_Device SET MeasuredIntervalSeconds = @Value WHERE Id = @Id",
                        new { Value = measured, Id = device.Id }, tran);

                    device.MeasuredIntervalSeconds = measured;
                }

                // 1) 实时表 UPSERT
                //    人工改过的读数（IsManual=1）在该设备的一个上传周期内保持不动，
                //    周期一过就自动让位给实测值 —— 也就是「人工值最多顶一个上报间隔」。
                //    周期优先用实测值（设备真正在按什么节奏报），没有实测值再用设定值，最后 60 秒兜底。
                int keepSeconds = device.MeasuredIntervalSeconds.HasValue && device.MeasuredIntervalSeconds.Value > 0
                    ? device.MeasuredIntervalSeconds.Value
                    : (device.UploadIntervalSeconds.HasValue && device.UploadIntervalSeconds.Value > 0
                        ? device.UploadIntervalSeconds.Value
                        : DefaultManualKeepSeconds);

                int affected = await conn.ExecuteAsync(
                    @"UPDATE MON_Data
                      SET Value = CASE WHEN IsManual = 1 AND TIMESTAMPDIFF(SECOND, ManualTime, NOW()) < @KeepSeconds
                                       THEN Value ELSE @Value END,
                          CollectTime = CASE WHEN IsManual = 1 AND TIMESTAMPDIFF(SECOND, ManualTime, NOW()) < @KeepSeconds
                                             THEN CollectTime ELSE @CollectTime END,
                          IsManual = CASE WHEN IsManual = 1 AND TIMESTAMPDIFF(SECOND, ManualTime, NOW()) < @KeepSeconds
                                          THEN 1 ELSE 0 END,
                          ManualTime = CASE WHEN IsManual = 1 AND TIMESTAMPDIFF(SECOND, ManualTime, NOW()) < @KeepSeconds
                                            THEN ManualTime ELSE NULL END,
                          ManualBy = CASE WHEN IsManual = 1 AND TIMESTAMPDIFF(SECOND, ManualTime, NOW()) < @KeepSeconds
                                          THEN ManualBy ELSE NULL END,
                          UpdateTime = NOW()
                      WHERE DeviceId = @DeviceId AND MonTypeId = @MonTypeId",
                    new
                    {
                        DeviceId = device.Id,
                        MonTypeId = cfg.MonTypeId,
                        Value = item.V,
                        CollectTime = collectTime,
                        KeepSeconds = keepSeconds
                    },
                    tran);

                if (affected == 0)
                {
                    try
                    {
                        await conn.ExecuteAsync(
                            @"INSERT INTO MON_Data (DeviceId, MonTypeId, Value, CollectTime, UpdateTime, IsManual)
                              VALUES (@DeviceId, @MonTypeId, @Value, @CollectTime, NOW(), 0)",
                            new { DeviceId = device.Id, MonTypeId = cfg.MonTypeId, Value = item.V, CollectTime = collectTime },
                            tran);
                    }
                    catch (MySqlException ex) when (ex.Number == 1062)
                    {
                        // 并发下另一条请求刚插进去，改成更新即可
                        await conn.ExecuteAsync(
                            @"UPDATE MON_Data
                              SET Value = CASE WHEN IsManual = 1 AND TIMESTAMPDIFF(SECOND, ManualTime, NOW()) < @KeepSeconds
                                               THEN Value ELSE @Value END,
                                  CollectTime = CASE WHEN IsManual = 1 AND TIMESTAMPDIFF(SECOND, ManualTime, NOW()) < @KeepSeconds
                                                     THEN CollectTime ELSE @CollectTime END,
                                  IsManual = CASE WHEN IsManual = 1 AND TIMESTAMPDIFF(SECOND, ManualTime, NOW()) < @KeepSeconds
                                                  THEN 1 ELSE 0 END,
                                  ManualTime = CASE WHEN IsManual = 1 AND TIMESTAMPDIFF(SECOND, ManualTime, NOW()) < @KeepSeconds
                                                    THEN ManualTime ELSE NULL END,
                                  ManualBy = CASE WHEN IsManual = 1 AND TIMESTAMPDIFF(SECOND, ManualTime, NOW()) < @KeepSeconds
                                                  THEN ManualBy ELSE NULL END,
                                  UpdateTime = NOW()
                              WHERE DeviceId = @DeviceId AND MonTypeId = @MonTypeId",
                            new
                            {
                                DeviceId = device.Id,
                                MonTypeId = cfg.MonTypeId,
                                Value = item.V,
                                CollectTime = collectTime,
                                KeepSeconds = keepSeconds
                            },
                            tran);
                    }
                }

                // 2) 历史表追加（按抽稀间隔，报警点另算，见下面的报警判定）
                bool historySaved = false;

                if (ShouldSaveHistory(device.Id, cfg.MonTypeId, saveInterval, collectTime))
                {
                    await conn.ExecuteAsync(
                        @"INSERT INTO MON_DataHistory (DeviceId, MonTypeId, Value, CollectTime, CreateTime)
                          VALUES (@DeviceId, @MonTypeId, @Value, @CollectTime, NOW())",
                        new { DeviceId = device.Id, MonTypeId = cfg.MonTypeId, Value = item.V, CollectTime = collectTime },
                        tran);

                    MarkHistorySaved(device.Id, cfg.MonTypeId, collectTime);
                    historySaved = true;
                }

                result.Accepted++;

                // 3) 报警判断
                // 补传的历史数据只入库，不报警（连带也不会有推送）
                bool isBackfill = (now - collectTime).TotalMinutes >= BackfillNoAlarmMinutes;

                if (cfg.AlarmEnabled && !isBackfill)
                {
                    decimal? min = cfg.MinValue ?? cfg.DefaultMin;
                    decimal? max = cfg.MaxValue ?? cfg.DefaultMax;

                    bool overMax = max.HasValue && item.V > max.Value;
                    bool underMin = min.HasValue && item.V < min.Value;

                    if (overMax || underMin)
                    {
                        // 又超限了：把「连续正常次数」清零。
                        // 不清的话数值贴着阈值抖动，正常那几次会一直累加，最后误判成已恢复。
                        await conn.ExecuteAsync(
                            @"UPDATE MON_Alarm
                              SET NormalCount = 0
                              WHERE DeviceId = @DeviceId AND MonTypeId = @MonTypeId AND Status = 0",
                            new { DeviceId = device.Id, MonTypeId = cfg.MonTypeId }, tran);

                        bool suppressed = await IsSuppressedAsync(conn, tran, device.Id, cfg.MonTypeId, suppressMinutes);
                        if (!suppressed)
                        {
                            string content = BuildAlarmContent(cfg, item.V, min, max, overMax);
                            int level = CalcLevel(item.V, min, max, overMax);

                            await conn.ExecuteAsync(
                                @"INSERT INTO MON_Alarm
                                    (DeviceId, MonTypeId, AlarmValue, `MinValue`, `MaxValue`, AlarmLevel,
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
                                      VALUES (@DeviceId, @MonTypeId, @Value, @CollectTime, NOW())",
                                    new { DeviceId = device.Id, MonTypeId = cfg.MonTypeId, Value = item.V, CollectTime = collectTime },
                                    tran);

                                MarkHistorySaved(device.Id, cfg.MonTypeId, collectTime);
                            }
                        }
                    }
                    else
                    {
                        // 在正常范围内：累计连续正常次数，够数就把未处理的报警自动关掉。
                        // 这样「温度早就回来了但没人点处理」不会再往上级升级推送。
                        result.Recovered += await TryRecoverAsync(conn, tran, device.Id, cfg.MonTypeId,
                                                                  item.V, collectTime, recoverCount);
                    }
                }
            }

            // 4) 刷新设备在线状态 + 记录「掉线后恢复」这条转折
            if (devices.Count > 0)
            {
                // 更新前先记下哪些设备原本是离线态，提交后统一写在线记录
                var wasOffline = devices
                                        .Where(d => d.OnlineStatus != 1)
                                        .Select(d => d.Id)
                                        .ToList();

                await conn.ExecuteAsync(
                    @"UPDATE MON_Device
                      SET LastDataTime = @Now, OnlineStatus = 1
                      WHERE Id IN @Ids",
                    new { Now = now, Ids = deviceIds }, tran);

                if (wasOffline.Count > 0)
                {
                    await conn.ExecuteAsync(
                        @"INSERT INTO MON_DeviceStatusLog (DeviceId, Status, ChangeTime)
                          VALUES (@DeviceId, 1, @Now)",
                        wasOffline.Select(id => new { DeviceId = id, Now = now }), tran);
                }
            }

            tran.Commit();

            result.Message = $"接收 {result.Accepted} 条，忽略 {result.Ignored} 条，新增报警 {result.Alarms} 条"
                           + (result.Recovered > 0 ? $"，自动恢复 {result.Recovered} 条" : "");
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
    /// 自动恢复需要连续多少次正常读数。优先读 SYS_Config 的 Alarm.RecoverNormalCount，
    /// 读不到用 3 次。0 表示关闭自动恢复（回到纯人工确认）。
    /// 结果缓存 30 秒，避免每条数据都查配置表。
    /// </summary>
    private async Task<int> ResolveRecoverNormalCountAsync(System.Data.IDbConnection conn, System.Data.IDbTransaction tran)
    {
        if (_recoverCountCache >= 0 && (DateTime.UtcNow - _recoverCountCacheTime).TotalSeconds < 30)
            return _recoverCountCache;

        int count = 3;

        try
        {
            string raw = await conn.ExecuteScalarAsync<string>(
                "SELECT ConfigValue FROM SYS_Config WHERE ConfigKey = 'Alarm.RecoverNormalCount'",
                null, tran);

            if (int.TryParse(raw, out int value) && value >= 0) count = value;
        }
        catch
        {
            // 读不到配置就用默认值，不能因此中断采集
        }

        _recoverCountCache = count;
        _recoverCountCacheTime = DateTime.UtcNow;
        return count;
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

    /// <summary>
    /// 是否需要为本条数据写历史。interval ≤ 0 表示不抽稀，每条都写。
    ///
    /// 判断用的是**数据自己的时间戳**，不是服务器收到的时间。
    /// 这一条对断网补传至关重要：设备联网后会把积压的几百条数据一口气发来，
    /// 如果按到达时间算，这些包几乎同时到，会全部被判成「间隔不足」而丢弃；
    /// 按数据时间算，它们之间本来就隔着一个上报周期，该存的全都会存下来。
    /// </summary>
    private static bool ShouldSaveHistory(int deviceId, int monTypeId, int interval, DateTime collectTime)
    {
        if (interval <= 0) return true;

        string key = deviceId + "_" + monTypeId;

        if (!LastSaveMap.TryGetValue(key, out DateTime last)) return true;

        double gap = (collectTime - last).TotalSeconds;

        // 时间倒退（设备时钟被校回、或补传顺序乱了）时不抽稀，宁可多存也不能丢
        if (gap < 0) return true;

        return gap >= interval;
    }

    private static void MarkHistorySaved(int deviceId, int monTypeId, DateTime collectTime)
    {
        LastSaveMap[deviceId + "_" + monTypeId] = collectTime;
    }

    /// <summary>
    /// 自动恢复：累计连续正常次数，够数就把该设备该指标所有未处理的报警置为「已恢复」。
    /// 返回本次恢复的条数。
    ///
    /// 拆成两步 UPDATE 而不是一条 CASE WHEN —— MySQL 的 UPDATE 里后面的赋值能看到
    /// 前面刚改过的值，写在一起容易出现「拿新值再算一次」的坑，分开更稳。
    ///
    /// needCount 传 0 表示关闭自动恢复，直接返回（回到纯人工确认）。
    /// </summary>
    private static async Task<int> TryRecoverAsync(
        System.Data.IDbConnection conn, System.Data.IDbTransaction tran,
        int deviceId, int monTypeId, decimal value, DateTime collectTime, int needCount)
    {
        if (needCount <= 0) return 0;

        // 没有未处理报警时这里影响 0 行，代价只有一次索引查找
        int affected = await conn.ExecuteAsync(
            @"UPDATE MON_Alarm
              SET NormalCount = NormalCount + 1
              WHERE DeviceId = @DeviceId AND MonTypeId = @MonTypeId AND Status = 0",
            new { DeviceId = deviceId, MonTypeId = monTypeId }, tran);

        if (affected == 0) return 0;

        return await conn.ExecuteAsync(
            @"UPDATE MON_Alarm
              SET Status = 3, RecoverTime = @RecoverTime, RecoverValue = @Value
              WHERE DeviceId = @DeviceId AND MonTypeId = @MonTypeId
                AND Status = 0 AND NormalCount >= @Need",
            new
            {
                DeviceId = deviceId,
                MonTypeId = monTypeId,
                RecoverTime = collectTime,
                Value = value,
                Need = needCount
            }, tran);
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
                AND AlarmTime >= DATE_ADD(NOW(), INTERVAL -@Minutes MINUTE)",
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

        /// <summary>1 在线 / 0 离线。收到数据前先看它，用来判断这是不是「掉线后恢复」</summary>
        public int OnlineStatus { get; set; }

        /// <summary>设定的上报周期（秒），软件给设备设的值</summary>
        public int? UploadIntervalSeconds { get; set; }

        /// <summary>实测上报周期（秒），采集服务自动测算</summary>
        public int? MeasuredIntervalSeconds { get; set; }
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
