using System.Data;
using Dapper;
using Wsy.Api.Data;
using Wsy.Api.Models;

namespace Wsy.Api.Services;

/// <summary>
/// 小程序业务查询。
///
/// 和后台的区别：只返回小程序要的字段（字段名短、结构扁平），
/// 因为小程序跑在用户手机上，流量和渲染都敏感。
/// </summary>
public class MiniService
{
    private readonly DbConnectionFactory _db;
    private readonly IConfiguration _config;
    private readonly WeChatService _weChat;
    private readonly ILogger<MiniService> _logger;

    public MiniService(DbConnectionFactory db, IConfiguration config, WeChatService weChat, ILogger<MiniService> logger)
    {
        _db = db;
        _config = config;
        _weChat = weChat;
        _logger = logger;
    }

    #region 登录

    /// <summary>
    /// 小程序登录。两种路径：
    ///   1. 已绑定过 openid —— 直接发 token
    ///   2. 未绑定 —— 校验后台账号密码，把 openid 绑到该账号，再发 token
    ///
    /// 这样现场人员不用多记一套账号，直接用后台账号登小程序。
    /// </summary>
    public async Task<MiniLoginResult> LoginAsync(string code, string userName, string password)
    {
        var result = new MiniLoginResult();

        string openId = null;

        // 配了 AppId 才走微信换 openid；开发阶段没配就允许空 openid 登录
        if (!string.IsNullOrWhiteSpace(code) && _weChat.IsConfigured)
        {
            var (id, error) = await _weChat.Code2SessionAsync(code);
            if (string.IsNullOrEmpty(id))
            {
                result.Message = error ?? "微信登录失败";
                return result;
            }
            openId = id;
        }

        using var conn = _db.Create();

        // 1) 已绑定：直接登录
        if (!string.IsNullOrEmpty(openId))
        {
            var bound = await conn.QueryFirstOrDefaultAsync<UserRow>(
                @"SELECT TOP 1 u.Id, u.UserName, u.RealName, u.Status, u.OpenId,
                         u.AlertLevelId, lv.LevelName AS AlertLevelName, lv.SortOrder AS AlertLevelSort
                  FROM SYS_User u
                  LEFT JOIN SYS_AlertLevel lv ON lv.Id = u.AlertLevelId
                  WHERE u.OpenId = @OpenId",
                new { OpenId = openId });

            if (bound != null)
            {
                if (bound.Status != 1)
                {
                    result.Message = "该账号已停用，请联系管理员";
                    return result;
                }

                return BuildSuccess(bound);
            }
        }

        // 2) 未绑定：需要账号密码
        if (string.IsNullOrWhiteSpace(userName) || string.IsNullOrWhiteSpace(password))
        {
            result.NeedBind = true;
            result.Message = "首次使用请用后台账号绑定";
            return result;
        }

        var user = await conn.QueryFirstOrDefaultAsync<UserRow>(
            @"SELECT TOP 1 u.Id, u.UserName, u.RealName, u.Status, u.PasswordHash, u.OpenId,
                     u.AlertLevelId, lv.LevelName AS AlertLevelName, lv.SortOrder AS AlertLevelSort
              FROM SYS_User u
              LEFT JOIN SYS_AlertLevel lv ON lv.Id = u.AlertLevelId
              WHERE u.UserName = @UserName",
            new { UserName = userName.Trim() });

        if (user == null || !PasswordHasher.Verify(password, user.PasswordHash))
        {
            result.Message = "账号或密码不正确";
            return result;
        }

        if (user.Status != 1)
        {
            result.Message = "该账号已停用，请联系管理员";
            return result;
        }

        // 绑定 openid（一个账号只能绑一个微信）
        if (!string.IsNullOrEmpty(openId))
        {
            await conn.ExecuteAsync(
                "UPDATE SYS_User SET OpenId = @OpenId WHERE Id = @Id",
                new { OpenId = openId, Id = user.Id });
        }

        return BuildSuccess(user);
    }

    private MiniLoginResult BuildSuccess(UserRow user)
    {
        var jwt = new JwtHelper(_config);

        return new MiniLoginResult
        {
            Success = true,
            Message = "登录成功",
            Token = jwt.CreateToken(user.Id, user.UserName, user.RealName),
            UserId = user.Id,
            RealName = string.IsNullOrEmpty(user.RealName) ? user.UserName : user.RealName,
            AlertLevelId = user.AlertLevelId,
            AlertLevelName = user.AlertLevelName,
            AlertLevelSort = user.AlertLevelSort
        };
    }

    #endregion

    #region 概览与设备

    /// <summary>首页概览：设备数、在线数、今日报警、未处理报警。</summary>
    public async Task<object> GetOverviewAsync()
    {
        using var conn = _db.Create();

        var row = await conn.QueryFirstAsync(@"
SELECT
    (SELECT COUNT(1) FROM MON_Device WHERE Status = 1) AS deviceTotal,
    (SELECT COUNT(1) FROM MON_Device WHERE Status = 1 AND OnlineStatus = 1) AS deviceOnline,
    (SELECT COUNT(1) FROM MON_Alarm WHERE AlarmTime >= CAST(GETDATE() AS DATE)) AS alarmToday,
    (SELECT COUNT(1) FROM MON_Alarm WHERE Status = 0) AS alarmUnhandled");

        int total = (int)row.deviceTotal;
        int online = (int)row.deviceOnline;

        return new
        {
            deviceTotal = total,
            deviceOnline = online,
            onlineRate = total == 0 ? 0 : Math.Round(online * 100.0 / total, 1),
            alarmToday = (int)row.alarmToday,
            alarmUnhandled = (int)row.alarmUnhandled
        };
    }

    /// <summary>设备列表（带最新读数和未处理报警数）。</summary>
    public async Task<List<object>> GetDevicesAsync(string keyword, int? areaId)
    {
        using var conn = _db.Create();

        var devices = (await conn.QueryAsync(@"
SELECT d.Id, d.DeviceNo, d.DeviceName, d.OnlineStatus, d.LastDataTime,
       ISNULL(a.AreaName, '') AS AreaName, ISNULL(t.TypeName, '') AS DeviceTypeName
FROM MON_Device d
LEFT JOIN MON_Area a ON a.Id = d.AreaId
LEFT JOIN MON_DeviceType t ON t.Id = d.DeviceTypeId
WHERE d.Status = 1
  AND (@Keyword = '' OR d.DeviceName LIKE '%' + @Keyword + '%' OR d.DeviceNo LIKE '%' + @Keyword + '%')
  AND (@AreaId IS NULL OR d.AreaId = @AreaId)
ORDER BY d.Id", new { Keyword = keyword ?? "", AreaId = areaId })).ToList();

        if (devices.Count == 0) return new List<object>();

        var ids = devices.Select(d => (int)d.Id).ToList();

        var readings = (await conn.QueryAsync(@"
SELECT dt.DeviceId, dt.MonTypeId, t.TypeName, t.Unit, t.DecimalDigits,
       dt.MinValue, dt.MaxValue, t.DefaultMin, t.DefaultMax,
       d.Value, d.CollectTime
FROM MON_Device_Type dt
INNER JOIN MON_Type t ON t.Id = dt.MonTypeId
LEFT JOIN MON_Data d ON d.DeviceId = dt.DeviceId AND d.MonTypeId = dt.MonTypeId
WHERE dt.DeviceId IN @Ids
ORDER BY dt.Sort, t.Sort", new { Ids = ids })).ToList();

        var alarmCounts = (await conn.QueryAsync(
            @"SELECT DeviceId, COUNT(1) AS Cnt FROM MON_Alarm
              WHERE Status = 0 AND DeviceId IN @Ids GROUP BY DeviceId",
            new { Ids = ids }))
            .ToDictionary(x => (int)x.DeviceId, x => (int)x.Cnt);

        var result = new List<object>();

        foreach (var device in devices)
        {
            int deviceId = (int)device.Id;

            var items = readings.Where(r => (int)r.DeviceId == deviceId).Select(r =>
            {
                decimal? min = (decimal?)r.MinValue ?? (decimal?)r.DefaultMin;
                decimal? max = (decimal?)r.MaxValue ?? (decimal?)r.DefaultMax;
                decimal? value = (decimal?)r.Value;

                bool isAlarm = value.HasValue &&
                               ((min.HasValue && value < min) || (max.HasValue && value > max));

                int digits = (int)r.DecimalDigits;

                return (object)new
                {
                    typeName = (string)r.TypeName,
                    unit = (string)r.Unit ?? "",
                    value,
                    displayValue = value.HasValue ? Math.Round(value.Value, digits).ToString("F" + digits) : "--",
                    minValue = min,
                    maxValue = max,
                    isAlarm,
                    collectTime = (DateTime?)r.CollectTime
                };
            }).ToList();

            result.Add(new
            {
                id = deviceId,
                deviceNo = (string)device.DeviceNo,
                deviceName = (string)device.DeviceName,
                areaName = (string)device.AreaName,
                deviceTypeName = (string)device.DeviceTypeName,
                onlineStatus = (int)device.OnlineStatus,
                lastDataTime = (DateTime?)device.LastDataTime,
                alarmCount = alarmCounts.ContainsKey(deviceId) ? alarmCounts[deviceId] : 0,
                items
            });
        }

        return result;
    }

    /// <summary>单台设备详情（设备信息 + 全部指标读数 + 阈值）。</summary>
    public async Task<object> GetDeviceDetailAsync(int deviceId)
    {
        using var conn = _db.Create();

        var device = await conn.QueryFirstOrDefaultAsync(@"
SELECT d.Id, d.DeviceNo, d.DeviceName, d.OnlineStatus, d.LastDataTime, d.InstallAddress,
       ISNULL(a.AreaName, '') AS AreaName, ISNULL(t.TypeName, '') AS DeviceTypeName
FROM MON_Device d
LEFT JOIN MON_Area a ON a.Id = d.AreaId
LEFT JOIN MON_DeviceType t ON t.Id = d.DeviceTypeId
WHERE d.Id = @Id", new { Id = deviceId });

        if (device == null) return null;

        var readings = (await conn.QueryAsync(@"
SELECT dt.MonTypeId, t.TypeName, t.Unit, t.DecimalDigits,
       dt.MinValue, dt.MaxValue, t.DefaultMin, t.DefaultMax,
       d.Value, d.CollectTime
FROM MON_Device_Type dt
INNER JOIN MON_Type t ON t.Id = dt.MonTypeId
LEFT JOIN MON_Data d ON d.DeviceId = dt.DeviceId AND d.MonTypeId = dt.MonTypeId
WHERE dt.DeviceId = @Id
ORDER BY dt.Sort, t.Sort", new { Id = deviceId })).ToList();

        var items = readings.Select(r =>
        {
            decimal? min = (decimal?)r.MinValue ?? (decimal?)r.DefaultMin;
            decimal? max = (decimal?)r.MaxValue ?? (decimal?)r.DefaultMax;
            decimal? value = (decimal?)r.Value;
            int digits = (int)r.DecimalDigits;

            bool isAlarm = value.HasValue &&
                           ((min.HasValue && value < min) || (max.HasValue && value > max));

            return new
            {
                monTypeId = (int)r.MonTypeId,
                typeName = (string)r.TypeName,
                unit = (string)r.Unit ?? "",
                decimalDigits = digits,
                value,
                displayValue = value.HasValue ? Math.Round(value.Value, digits).ToString("F" + digits) : "--",
                minValue = min,
                maxValue = max,
                isAlarm,
                collectTime = (DateTime?)r.CollectTime
            };
        }).ToList();

        return new
        {
            id = (int)device.Id,
            deviceNo = (string)device.DeviceNo,
            deviceName = (string)device.DeviceName,
            areaName = (string)device.AreaName,
            deviceTypeName = (string)device.DeviceTypeName,
            installAddress = (string)device.InstallAddress ?? "",
            onlineStatus = (int)device.OnlineStatus,
            lastDataTime = (DateTime?)device.LastDataTime,
            items
        };
    }

    #endregion

    #region 历史数据

    /// <summary>历史曲线点（最多 500 个点，够画图不卡）。</summary>
    public async Task<object> GetHistoryAsync(int deviceId, int monTypeId, DateTime? begin, DateTime? end)
    {
        using var conn = _db.Create();

        DateTime beginTime = begin ?? DateTime.Now.AddHours(-12);
        DateTime endTime = end ?? DateTime.Now;

        var rows = (await conn.QueryAsync(@"
SELECT TOP 500 Value, CollectTime
FROM MON_DataHistory
WHERE DeviceId = @DeviceId AND MonTypeId = @MonTypeId
  AND CollectTime >= @Begin AND CollectTime <= @End
ORDER BY CollectTime", new { DeviceId = deviceId, MonTypeId = monTypeId, Begin = beginTime, End = endTime }))
            .ToList();

        var type = await conn.QueryFirstOrDefaultAsync(
            "SELECT TypeName, Unit, DecimalDigits FROM MON_Type WHERE Id = @Id", new { Id = monTypeId });

        return new
        {
            typeName = type == null ? "" : (string)type.TypeName,
            unit = type == null ? "" : ((string)type.Unit ?? ""),
            labels = rows.Select(r => ((DateTime)r.CollectTime).ToString("MM-dd HH:mm")).ToList(),
            values = rows.Select(r => (decimal)r.Value).ToList()
        };
    }

    #endregion

    #region 报警

    /// <summary>报警列表，分页。</summary>
    public async Task<object> GetAlarmsAsync(int? status, int pageIndex, int pageSize)
    {
        using var conn = _db.Create();

        if (pageIndex < 1) pageIndex = 1;
        if (pageSize < 1 || pageSize > 100) pageSize = 20;

        int total = await conn.ExecuteScalarAsync<int>(
            @"SELECT COUNT(1) FROM MON_Alarm WHERE (@Status IS NULL OR Status = @Status)",
            new { Status = status });

        var rows = (await conn.QueryAsync(@"
SELECT a.Id, a.DeviceId, a.AlarmValue, a.AlarmLevel, a.AlarmContent, a.AlarmTime,
       a.Status, a.HandleUserName, a.HandleTime, a.HandleRemark,
       d.DeviceName, d.DeviceNo, ISNULL(t.TypeName, '') AS TypeName, ISNULL(t.Unit, '') AS Unit,
       ISNULL(ar.AreaName, '') AS AreaName
FROM MON_Alarm a
INNER JOIN MON_Device d ON d.Id = a.DeviceId
LEFT JOIN MON_Type t ON t.Id = a.MonTypeId
LEFT JOIN MON_Area ar ON ar.Id = d.AreaId
WHERE (@Status IS NULL OR a.Status = @Status)
ORDER BY a.AlarmTime DESC
OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY",
            new { Status = status, Skip = (pageIndex - 1) * pageSize, Take = pageSize })).ToList();

        return new
        {
            total,
            pageIndex,
            pageSize,
            hasMore = pageIndex * pageSize < total,
            items = rows.Select(r => new
            {
                id = (int)r.Id,
                deviceName = (string)r.DeviceName,
                deviceNo = (string)r.DeviceNo,
                areaName = (string)r.AreaName,
                typeName = (string)r.TypeName,
                unit = (string)r.Unit,
                alarmValue = (decimal)r.AlarmValue,
                alarmLevel = (int)r.AlarmLevel,
                content = (string)r.AlarmContent,
                alarmTime = (DateTime)r.AlarmTime,
                status = (int)r.Status,
                handleUserName = (string)r.HandleUserName,
                handleTime = (DateTime?)r.HandleTime,
                handleRemark = (string)r.HandleRemark
            }).ToList()
        };
    }

    /// <summary>处理报警。status：1 已处理，2 忽略。</summary>
    public async Task<(bool Success, string Message)> HandleAlarmAsync(int alarmId, int userId, string userName, int status, string remark)
    {
        using var conn = _db.Create();

        if (status != 1 && status != 2) return (false, "处理状态不合法");

        int affected = await conn.ExecuteAsync(@"
UPDATE MON_Alarm
SET Status = @Status, HandleUserId = @UserId, HandleUserName = @UserName,
    HandleTime = GETDATE(), HandleRemark = @Remark
WHERE Id = @Id AND Status = 0",
            new { Status = status, UserId = userId, UserName = userName, Remark = remark, Id = alarmId });

        if (affected == 0) return (false, "该报警不存在或已处理过");

        return (true, status == 1 ? "已标记为处理完成" : "已忽略");
    }

    #endregion

    #region 订阅消息

    /// <summary>
    /// 用户在小程序里点了「允许接收报警通知」，把授权次数记下来。
    /// 一次性订阅每授权一次只能推一条，所以要累加。
    /// openId 直接从用户表取，小程序端不用关心。
    /// </summary>
    public async Task<(bool Success, string Message)> SaveSubscribeAsync(int userId, int addCount)
    {
        if (addCount <= 0) addCount = 1;

        using var conn = _db.Create();

        string openId = await conn.ExecuteScalarAsync<string>(
            "SELECT OpenId FROM SYS_User WHERE Id = @Id", new { Id = userId });

        if (string.IsNullOrWhiteSpace(openId))
        {
            return (false, "该账号还未绑定微信，请先在小程序里用账号密码登录一次");
        }

        string templateId = _config["MiniProgram:SubscribeTemplateId"] ?? "";

        int exists = await conn.ExecuteScalarAsync<int>(
            @"SELECT COUNT(1) FROM MON_Subscriber
              WHERE UserId = @UserId AND OpenId = @OpenId AND TemplateId = @TemplateId",
            new { UserId = userId, OpenId = openId, TemplateId = templateId });

        if (exists == 0)
        {
            await conn.ExecuteAsync(
                @"INSERT INTO MON_Subscriber (UserId, OpenId, TemplateId, RemainCount, UpdateTime)
                  VALUES (@UserId, @OpenId, @TemplateId, @Count, GETDATE())",
                new { UserId = userId, OpenId = openId, TemplateId = templateId, Count = addCount });
        }
        else
        {
            await conn.ExecuteAsync(
                @"UPDATE MON_Subscriber SET RemainCount = RemainCount + @Count, UpdateTime = GETDATE()
                  WHERE UserId = @UserId AND OpenId = @OpenId AND TemplateId = @TemplateId",
                new { UserId = userId, OpenId = openId, TemplateId = templateId, Count = addCount });
        }

        int remain = await conn.ExecuteScalarAsync<int>(
            @"SELECT RemainCount FROM MON_Subscriber
              WHERE UserId = @UserId AND OpenId = @OpenId AND TemplateId = @TemplateId",
            new { UserId = userId, OpenId = openId, TemplateId = templateId });

        return (true, $"已开启，剩余可接收 {remain} 条报警通知");
    }

    #endregion

    private class UserRow
    {
        public int Id { get; set; }
        public string UserName { get; set; }
        public string RealName { get; set; }
        public string PasswordHash { get; set; }
        public string OpenId { get; set; }
        public int Status { get; set; }

        /// <summary>报警层级 Id，null 表示不接收报警推送</summary>
        public int? AlertLevelId { get; set; }

        /// <summary>报警层级名称，如「工作人员」「管理层」「领导层」</summary>
        public string AlertLevelName { get; set; }

        /// <summary>层级顺序号，越小越先收到报警</summary>
        public int? AlertLevelSort { get; set; }
    }
}
