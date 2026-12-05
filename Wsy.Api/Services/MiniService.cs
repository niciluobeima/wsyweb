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
    /// 手机号快捷验证登录（一线人员的主入口）。
    ///
    /// 流程：wx.login 拿 code 换 openid + getPhoneNumber 拿 phoneCode 换手机号
    ///   → 按手机号在 SYS_User 里找人（管理员事先在后台只填姓名+手机号+层级）
    ///   → 找到就把 openid 绑上，发 token；找不到说明管理员还没建档。
    ///
    /// 工人全程不需要账号密码，也不需要能登后台。
    /// </summary>
    public async Task<MiniLoginResult> LoginByPhoneAsync(string loginCode, string phoneCode)
    {
        var result = new MiniLoginResult();

        if (!await _weChat.IsConfiguredAsync())
        {
            result.Message = "服务端还没配置小程序 AppId/AppSecret，暂时只能用账号密码登录";
            return result;
        }

        if (string.IsNullOrWhiteSpace(loginCode))
        {
            result.Message = "缺少微信登录 code，请重试";
            return result;
        }

        var (openId, openIdError) = await _weChat.Code2SessionAsync(loginCode);
        if (string.IsNullOrEmpty(openId))
        {
            result.Message = openIdError ?? "微信登录失败";
            return result;
        }

        var (phone, phoneError) = await _weChat.GetPhoneNumberAsync(phoneCode);
        if (string.IsNullOrEmpty(phone))
        {
            result.Message = phoneError ?? "没拿到手机号，请重试";
            return result;
        }

        using var conn = _db.Create();

        var user = await conn.QueryFirstOrDefaultAsync<UserRow>(
            @"SELECT u.Id, u.UserName, u.RealName, u.Status, u.OpenId, u.Phone,
                     u.AlertLevelId, lv.LevelName AS AlertLevelName, lv.SortOrder AS AlertLevelSort
              FROM SYS_User u
              LEFT JOIN SYS_AlertLevel lv ON lv.Id = u.AlertLevelId
              WHERE u.Phone = @Phone
              ORDER BY u.Id
              LIMIT 1",
            new { Phone = phone });

        if (user == null)
        {
            // 不告诉对方"你没被录入"以外的东西，避免手机号被拿去试探
            _logger.LogInformation("手机号登录失败：{Phone} 未在系统里建档", phone);
            result.Message = "手机号 " + phone + " 还没加入系统，请联系管理员添加";
            return result;
        }

        if (user.Status != 1)
        {
            result.Message = "该账号已停用，请联系管理员";
            return result;
        }

        // 一个微信只绑一个人：如果这个 openid 之前绑过别人（换手机号/换账号），先解开
        if (!string.IsNullOrEmpty(user.OpenId) && user.OpenId != openId)
        {
            await conn.ExecuteAsync(
                "UPDATE SYS_User SET OpenId = NULL WHERE OpenId = @OpenId AND Id <> @Id",
                new { OpenId = openId, Id = user.Id });
        }

        if (user.OpenId != openId)
        {
            await conn.ExecuteAsync(
                "UPDATE SYS_User SET OpenId = @OpenId, LastLoginTime = NOW(), CreateTime = IFNULL(CreateTime, NOW()) WHERE Id = @Id",
                new { OpenId = openId, Id = user.Id });
        }
        else
        {
            await conn.ExecuteAsync(
                "UPDATE SYS_User SET LastLoginTime = NOW(), CreateTime = IFNULL(CreateTime, NOW()) WHERE Id = @Id",
                new { Id = user.Id });
        }

        return BuildSuccess(user);
    }

    /// <summary>
    /// 绑定码登录（手机号授权走不通时的兜底）。
    /// 管理员在后台给某人生成 6 位绑定码，工人在小程序里输码即可绑定微信。
    /// 绑定成功立刻清空码，一码只用一次。
    /// </summary>
    /// <summary>
    /// 完善资料：自助注册出来的号补姓名和手机号。
    ///
    /// 为什么要补手机号：openid 只认微信账号，换微信号就断了；
    /// 手机号才是"人"的标识，报警指派、联系本人都靠它。
    ///
    /// 校验点：
    ///   · 姓名不能空（否则后台看到的还是"微信用户"，没法认人）
    ///   · 手机号 11 位数字且 1 开头
    ///   · 手机号不能和别人的重复（表里 Phone 是普通索引，没有唯一约束，得自己查）
    /// </summary>
    public async Task<(bool Success, string Message)> UpdateProfileAsync(int userId, string realName, string phone)
    {
        realName = (realName ?? "").Trim();
        phone = (phone ?? "").Trim();

        if (realName.Length < 1) return (false, "请填写姓名");
        if (realName.Length > 50) return (false, "姓名太长（最多 50 字）");

        if (phone.Length != 11 || !phone.All(char.IsDigit) || phone[0] != '1')
        {
            return (false, "请填写 11 位手机号");
        }

        using var conn = _db.Create();

        var dup = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM SYS_User WHERE Phone = @Phone AND Id <> @Id",
            new { Phone = phone, Id = userId });

        if (dup > 0) return (false, "这个手机号已被其他账号使用，请联系管理员");

        var affected = await conn.ExecuteAsync(
            "UPDATE SYS_User SET RealName = @RealName, Phone = @Phone, UpdateTime = NOW() WHERE Id = @Id",
            new { RealName = realName, Phone = phone, Id = userId });

        if (affected == 0) return (false, "账号不存在，请重新登录");

        _logger.LogInformation("用户 {UserId} 完善资料：{RealName} / {Phone}", userId, realName, phone);

        return (true, "已保存");
    }

    /// <summary>
    /// 自助注册 / 静默登录：微信里第一次打开就建号，之后自动认出。
    ///
    /// 和「绑定码」的区别：
    ///   · 绑定码 = 绑到管理员事先建好的账号
    ///   · 这里   = 没有账号就建一个（内部人员自己上手，不用管理员先建）
    ///
    /// 建出来的号是**最小权限**：
    ///   · AllowWebLogin = 0   不能登电脑后台
    ///   · AlertLevelId = NULL 没有报警层级 → 收不到推送，等管理员分配
    ///   · 无角色              后台功能一个都进不去
    /// 这样即使有人误打误撞注册了，也只能看到小程序里的公开数据，碰不到后台。
    /// </summary>
    public async Task<MiniLoginResult> SelfRegisterAsync(string loginCode, string realName)
    {
        var result = new MiniLoginResult();

        if (!await _weChat.IsConfiguredAsync())
        {
            result.Message = "服务端还没配置小程序 AppId/AppSecret，暂不能用微信登录";
            return result;
        }

        if (string.IsNullOrWhiteSpace(loginCode))
        {
            result.Message = "缺少微信登录 code，请重试";
            return result;
        }

        var (openId, openIdError) = await _weChat.Code2SessionAsync(loginCode);
        if (string.IsNullOrEmpty(openId))
        {
            result.Message = openIdError ?? "微信登录失败";
            return result;
        }

        using var conn = _db.Create();

        const string queryUser = @"
            SELECT u.Id, u.UserName, u.RealName, u.Status, u.OpenId, u.Phone,
                   u.AlertLevelId, lv.LevelName AS AlertLevelName, lv.SortOrder AS AlertLevelSort
            FROM SYS_User u
            LEFT JOIN SYS_AlertLevel lv ON lv.Id = u.AlertLevelId
            WHERE u.OpenId = @OpenId
            LIMIT 1";

        // 已经有号 → 当成普通登录
        var existing = await conn.QueryFirstOrDefaultAsync<UserRow>(queryUser, new { OpenId = openId });

        if (existing != null)
        {
            if (existing.Status != 1)
            {
                result.Message = "账号已停用，请联系管理员";
                return result;
            }

            await conn.ExecuteAsync(
                "UPDATE SYS_User SET LastLoginTime = NOW(), CreateTime = IFNULL(CreateTime, NOW()) WHERE Id = @Id",
                new { Id = existing.Id });

            return BuildSuccess(existing);
        }

        // 没有号 → 建一个
        string displayName = string.IsNullOrWhiteSpace(realName) ? "微信用户" : realName.Trim();
        if (displayName.Length > 50) displayName = displayName.Substring(0, 50);

        string baseName = "wx_" + openId.Substring(Math.Max(0, openId.Length - 8));
        string userName = baseName;

        int suffix = 0;
        while (await conn.ExecuteScalarAsync<int>(
                   "SELECT COUNT(*) FROM SYS_User WHERE UserName = @UserName", new { UserName = userName }) > 0)
        {
            suffix++;
            if (suffix > 99)
            {
                result.Message = "自动生成账号失败，请联系管理员";
                return result;
            }
            userName = baseName + "_" + suffix;
        }

        await conn.ExecuteAsync(
            @"INSERT INTO SYS_User (UserName, RealName, OpenId, PasswordHash, AllowWebLogin, Status, CreateTime, LastLoginTime)
              VALUES (@UserName, @RealName, @OpenId, NULL, 0, 1, NOW(), NOW())",
            new { UserName = userName, RealName = displayName, OpenId = openId });

        var created = await conn.QueryFirstOrDefaultAsync<UserRow>(queryUser, new { OpenId = openId });

        if (created == null)
        {
            result.Message = "注册失败，请重试";
            return result;
        }

        _logger.LogInformation("自助注册成功：{UserName}（{RealName}）", userName, displayName);

        return BuildSuccess(created);
    }

    public async Task<MiniLoginResult> LoginByCodeAsync(string loginCode, string bindCode)
    {
        var result = new MiniLoginResult();

        if (!await _weChat.IsConfiguredAsync())
        {
            result.Message = "服务端还没配置小程序 AppId/AppSecret，暂不能用绑定码登录";
            return result;
        }

        if (string.IsNullOrWhiteSpace(loginCode))
        {
            result.Message = "缺少微信登录 code，请重试";
            return result;
        }

        if (string.IsNullOrWhiteSpace(bindCode))
        {
            result.Message = "请输入绑定码";
            return result;
        }

        var (openId, openIdError) = await _weChat.Code2SessionAsync(loginCode);
        if (string.IsNullOrEmpty(openId))
        {
            result.Message = openIdError ?? "微信登录失败";
            return result;
        }

        using var conn = _db.Create();

        var user = await conn.QueryFirstOrDefaultAsync<UserRow>(
            @"SELECT u.Id, u.UserName, u.RealName, u.Status, u.OpenId, u.Phone,
                     u.AlertLevelId, lv.LevelName AS AlertLevelName, lv.SortOrder AS AlertLevelSort
              FROM SYS_User u
              LEFT JOIN SYS_AlertLevel lv ON lv.Id = u.AlertLevelId
              WHERE u.BindCode = @Code
              LIMIT 1",
            new { Code = bindCode.Trim() });

        if (user == null)
        {
            result.Message = "绑定码不正确，请向管理员确认";
            return result;
        }

        var expire = await conn.ExecuteScalarAsync<DateTime?>(
            "SELECT BindCodeExpire FROM SYS_User WHERE Id = @Id", new { Id = user.Id });

        if (expire.HasValue && expire.Value < DateTime.Now)
        {
            result.Message = "绑定码已过期，请让管理员重新生成";
            return result;
        }

        if (user.Status != 1)
        {
            result.Message = "该账号已停用，请联系管理员";
            return result;
        }

        // 一个微信只绑一个人：先把这个 openid 从别人身上摘掉
        await conn.ExecuteAsync(
            "UPDATE SYS_User SET OpenId = NULL WHERE OpenId = @OpenId AND Id <> @Id",
            new { OpenId = openId, Id = user.Id });

        // 绑定并作废码
        await conn.ExecuteAsync(
            @"UPDATE SYS_User
              SET OpenId = @OpenId, BindCode = NULL, BindCodeExpire = NULL, LastLoginTime = NOW(), CreateTime = IFNULL(CreateTime, NOW())
              WHERE Id = @Id",
            new { OpenId = openId, Id = user.Id });

        return BuildSuccess(user);
    }

    /// <summary>
    /// 账号密码登录（保留给管理员；也能把老账号绑到微信上）。
    /// 只允许 AllowWebLogin = 1 的账号走这条路，一线人员只能手机号登录。
    /// </summary>
    public async Task<MiniLoginResult> LoginAsync(string code, string userName, string password)
    {
        var result = new MiniLoginResult();

        string openId = null;

        // 配了 AppId 才走微信换 openid；开发阶段没配就允许空 openid 登录
        if (!string.IsNullOrWhiteSpace(code) && await _weChat.IsConfiguredAsync())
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
                @"SELECT u.Id, u.UserName, u.RealName, u.Status, u.OpenId,
                         u.AlertLevelId, lv.LevelName AS AlertLevelName, lv.SortOrder AS AlertLevelSort
                  FROM SYS_User u
                  LEFT JOIN SYS_AlertLevel lv ON lv.Id = u.AlertLevelId
                  WHERE u.OpenId = @OpenId
                  LIMIT 1",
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
            result.Message = "请用微信授权手机号登录，或输入管理员账号密码";
            return result;
        }

        var user = await conn.QueryFirstOrDefaultAsync<UserRow>(
            @"SELECT u.Id, u.UserName, u.RealName, u.Status, u.PasswordHash, u.OpenId,
                     u.AlertLevelId, lv.LevelName AS AlertLevelName, lv.SortOrder AS AlertLevelSort
              FROM SYS_User u
              LEFT JOIN SYS_AlertLevel lv ON lv.Id = u.AlertLevelId
              WHERE u.UserName = @UserName
                AND u.AllowWebLogin = 1
              LIMIT 1",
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

    /// <summary>
    /// 当前用户在设备维度的可见范围。
    ///
    /// 返回 null  = 不限制（管理层及以上，或没挂层级的管理账号，看全部）
    /// 返回列表  = 只能看这些设备；空列表表示一台都看不到（L1 但没分配设备）
    ///
    /// 规则：按 SYS_AlertLevel.SortOrder 判断，1 级（工作人员）只能看分给自己的设备。
    /// </summary>
    private async Task<List<int>> GetVisibleDeviceIdsAsync(IDbConnection conn, int userId)
    {
        if (userId <= 0) return new List<int>();

        var row = await conn.QueryFirstOrDefaultAsync(
            @"SELECT IFNULL(lv.SortOrder, 0) AS LevelSort
              FROM SYS_User u
              LEFT JOIN SYS_AlertLevel lv ON lv.Id = u.AlertLevelId
              WHERE u.Id = @Id", new { Id = userId });

        if (row == null) return new List<int>();

        int levelSort = Convert.ToInt32(row.LevelSort ?? 0);

        // 0 = 没挂层级（后台管理账号）看全部；2 级及以上也看全部
        if (levelSort == 0 || levelSort >= 2) return null;

        return (await conn.QueryAsync<int>(
            "SELECT DeviceId FROM SYS_User_Device WHERE UserId = @Id",
            new { Id = userId })).ToList();
    }

    /// <summary>把可见范围转成 SQL 参数：Limited=0 表示不过滤，1 表示按 Ids 过滤（空列表用 0 占位保证 IN 合法）。</summary>
    private static (int Limited, List<int> Ids) BuildScopeParam(List<int> visibleIds)
    {
        if (visibleIds == null) return (0, new List<int> { 0 });
        return (1, visibleIds.Count > 0 ? visibleIds : new List<int> { 0 });
    }

    /// <summary>首页概览：设备数、在线数、今日报警、未处理报警。按用户可见范围统计。</summary>
    public async Task<object> GetOverviewAsync(int userId)
    {
        using var conn = _db.Create();

        var visible = await GetVisibleDeviceIdsAsync(conn, userId);
        var scope = BuildScopeParam(visible);

        var row = await conn.QueryFirstAsync(@"
SELECT
    (SELECT COUNT(1) FROM MON_Device WHERE Status = 1 AND (@Limited = 0 OR Id IN @Ids)) AS deviceTotal,
    (SELECT COUNT(1) FROM MON_Device WHERE Status = 1 AND OnlineStatus = 1 AND (@Limited = 0 OR Id IN @Ids)) AS deviceOnline,
    (SELECT COUNT(1) FROM MON_Alarm WHERE AlarmTime >= CAST(NOW() AS DATE)
        AND (@Limited = 0 OR DeviceId IN @Ids)) AS alarmToday,
    (SELECT COUNT(1) FROM MON_Alarm WHERE Status = 0 AND (@Limited = 0 OR DeviceId IN @Ids)) AS alarmUnhandled",
            new { scope.Limited, scope.Ids });

        int total = (int)row.deviceTotal;
        int online = (int)row.deviceOnline;

        return new
        {
            deviceTotal = total,
            deviceOnline = online,
            onlineRate = total == 0 ? 0 : Math.Round(online * 100.0 / total, 1),
            alarmToday = (int)row.alarmToday,
            alarmUnhandled = (int)row.alarmUnhandled,
            // 前端据此提示「你还没有分配设备」
            scoped = visible != null,
            visibleDeviceCount = visible == null ? -1 : visible.Count
        };
    }

    /// <summary>设备列表（带最新读数和未处理报警数）。只返回当前用户有权限看的设备。</summary>
    public async Task<List<object>> GetDevicesAsync(string keyword, int? areaId, int userId)
    {
        using var conn = _db.Create();

        var visible = await GetVisibleDeviceIdsAsync(conn, userId);
        var scope = BuildScopeParam(visible);

        var devices = (await conn.QueryAsync(@"
SELECT d.Id, d.DeviceNo, d.DeviceName, d.OnlineStatus, d.LastDataTime,
       IFNULL(a.AreaName, '') AS AreaName, IFNULL(t.TypeName, '') AS DeviceTypeName
FROM MON_Device d
LEFT JOIN MON_Area a ON a.Id = d.AreaId
LEFT JOIN MON_DeviceType t ON t.Id = d.DeviceTypeId
WHERE d.Status = 1
  AND (@Limited = 0 OR d.Id IN @Ids)
  AND (@Keyword = '' OR d.DeviceName LIKE CONCAT('%', @Keyword, '%') OR d.DeviceNo LIKE CONCAT('%', @Keyword, '%'))
  AND (@AreaId IS NULL OR d.AreaId = @AreaId)
ORDER BY d.Id",
            new { scope.Limited, scope.Ids, Keyword = keyword ?? "", AreaId = areaId })).ToList();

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

    /// <summary>单台设备详情（设备信息 + 全部指标读数 + 阈值）。无权限的设备返回 null。</summary>
    public async Task<object> GetDeviceDetailAsync(int deviceId, int userId)
    {
        using var conn = _db.Create();

        var visible = await GetVisibleDeviceIdsAsync(conn, userId);
        if (visible != null && !visible.Contains(deviceId)) return null;

        var device = await conn.QueryFirstOrDefaultAsync(@"
SELECT d.Id, d.DeviceNo, d.DeviceName, d.OnlineStatus, d.LastDataTime, d.InstallAddress,
       IFNULL(a.AreaName, '') AS AreaName, IFNULL(t.TypeName, '') AS DeviceTypeName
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

    /// <summary>历史曲线点（最多 500 个点，够画图不卡）。无权限的设备返回空。</summary>
    public async Task<object> GetHistoryAsync(int deviceId, int monTypeId, DateTime? begin, DateTime? end, int userId)
    {
        using var conn = _db.Create();

        var visible = await GetVisibleDeviceIdsAsync(conn, userId);
        if (visible != null && !visible.Contains(deviceId))
        {
            return new { typeName = "", unit = "", labels = new List<string>(), values = new List<decimal>() };
        }

        DateTime beginTime = begin ?? DateTime.Now.AddHours(-12);
        DateTime endTime = end ?? DateTime.Now;

        // 手机屏幕最多画得下两三百个点，先按时间桶聚合再取，保证「覆盖整个区间」而不是「取最老的前 500 条」。
        // 以前直接 LIMIT 500 不排序聚合，查 7 天时只会返回区间最开始的几千秒，图上看着像数据断了一半。
        int rangeSeconds = Math.Max(60, (int)(endTime - beginTime).TotalSeconds);
        int bucket = Math.Max(1, rangeSeconds / 240);

        var rows = (await conn.QueryAsync(@"
SELECT ROUND(AVG(Value), 3) AS Value, MIN(CollectTime) AS CollectTime
FROM MON_DataHistory
WHERE DeviceId = @DeviceId AND MonTypeId = @MonTypeId
  AND CollectTime >= @Begin AND CollectTime <= @End
GROUP BY FLOOR(UNIX_TIMESTAMP(CollectTime) / @Bucket)
ORDER BY CollectTime
LIMIT 500", new { DeviceId = deviceId, MonTypeId = monTypeId, Begin = beginTime, End = endTime, Bucket = bucket }))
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

    /// <summary>报警列表，分页。只返回当前用户有权限看的设备产生的报警。</summary>
    public async Task<object> GetAlarmsAsync(int? status, int pageIndex, int pageSize, int userId, int? deviceId = null)
    {
        using var conn = _db.Create();

        if (pageIndex < 1) pageIndex = 1;
        if (pageSize < 1 || pageSize > 100) pageSize = 20;

        var visible = await GetVisibleDeviceIdsAsync(conn, userId);
        var scope = BuildScopeParam(visible);

        int total = await conn.ExecuteScalarAsync<int>(
            @"SELECT COUNT(1) FROM MON_Alarm
              WHERE (@Status IS NULL OR Status = @Status)
                AND (@DeviceId IS NULL OR DeviceId = @DeviceId)
                AND (@Limited = 0 OR DeviceId IN @Ids)",
            new { scope.Limited, scope.Ids, Status = status, DeviceId = deviceId });

        var rows = (await conn.QueryAsync(@"
SELECT a.Id, a.DeviceId, a.AlarmValue, a.AlarmLevel, a.AlarmContent, a.AlarmTime,
       a.Status, a.HandleUserName, a.HandleTime, a.HandleRemark,
       d.DeviceName, d.DeviceNo, IFNULL(t.TypeName, '') AS TypeName, IFNULL(t.Unit, '') AS Unit,
       IFNULL(ar.AreaName, '') AS AreaName
FROM MON_Alarm a
INNER JOIN MON_Device d ON d.Id = a.DeviceId
LEFT JOIN MON_Type t ON t.Id = a.MonTypeId
LEFT JOIN MON_Area ar ON ar.Id = d.AreaId
WHERE (@Status IS NULL OR a.Status = @Status)
  AND (@DeviceId IS NULL OR a.DeviceId = @DeviceId)
  AND (@Limited = 0 OR a.DeviceId IN @Ids)
ORDER BY a.AlarmTime DESC
LIMIT @Take OFFSET @Skip",
            new { scope.Limited, scope.Ids, Status = status, DeviceId = deviceId, Skip = (pageIndex - 1) * pageSize, Take = pageSize })).ToList();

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

    /// <summary>报警详情。只能看自己可见设备的报警，看不到的按“不存在”处理。</summary>
    public async Task<object> GetAlarmAsync(int alarmId, int userId)
    {
        using var conn = _db.Create();

        var visible = await GetVisibleDeviceIdsAsync(conn, userId);
        var scope = BuildScopeParam(visible);

        var row = await conn.QueryFirstOrDefaultAsync(@"
SELECT a.Id, a.DeviceId, a.AlarmValue, a.AlarmLevel, a.AlarmContent, a.AlarmTime,
       a.Status, a.HandleUserName, a.HandleTime, a.HandleRemark, a.MinValue, a.MaxValue,
       d.DeviceName, d.DeviceNo, IFNULL(t.TypeName, '') AS TypeName, IFNULL(t.Unit, '') AS Unit,
       IFNULL(t.DecimalDigits, 1) AS DecimalDigits, IFNULL(ar.AreaName, '') AS AreaName
FROM MON_Alarm a
INNER JOIN MON_Device d ON d.Id = a.DeviceId
LEFT JOIN MON_Type t ON t.Id = a.MonTypeId
LEFT JOIN MON_Area ar ON ar.Id = d.AreaId
WHERE a.Id = @Id AND (@Limited = 0 OR a.DeviceId IN @Ids)",
            new { Id = alarmId, scope.Limited, scope.Ids });

        if (row == null) return null;

        return new
        {
            id = (int)row.Id,
            deviceId = (int)row.DeviceId,
            deviceName = (string)row.DeviceName,
            deviceNo = (string)row.DeviceNo,
            areaName = (string)row.AreaName,
            typeName = (string)row.TypeName,
            unit = (string)row.Unit,
            alarmValue = (decimal)row.AlarmValue,
            alarmLevel = (int)row.AlarmLevel,
            content = (string)row.AlarmContent,
            alarmTime = (DateTime)row.AlarmTime,
            status = (int)row.Status,
            handleUserName = (string)row.HandleUserName,
            handleTime = (DateTime?)row.HandleTime,
            handleRemark = (string)row.HandleRemark,
            minValue = (decimal?)row.MinValue,
            maxValue = (decimal?)row.MaxValue,
            decimalDigits = (int)row.DecimalDigits
        };
    }

    /// <summary>处理报警。status：1 已处理，2 忽略。只能处理自己可见设备的报警。</summary>
    public async Task<(bool Success, string Message)> HandleAlarmAsync(int alarmId, int userId, string userName, int status, string remark)    {
        using var conn = _db.Create();

        if (status != 1 && status != 2) return (false, "处理状态不合法");

        var visible = await GetVisibleDeviceIdsAsync(conn, userId);
        if (visible != null)
        {
            int deviceId = await conn.ExecuteScalarAsync<int>(
                "SELECT DeviceId FROM MON_Alarm WHERE Id = @Id", new { Id = alarmId });

            if (deviceId == 0) return (false, "该报警不存在");
            if (!visible.Contains(deviceId)) return (false, "这条报警不在你负责的设备范围内");
        }

        int affected = await conn.ExecuteAsync(@"
UPDATE MON_Alarm
SET Status = @Status, HandleUserId = @UserId, HandleUserName = @UserName,
    HandleTime = NOW(), HandleRemark = @Remark
WHERE Id = @Id AND Status = 0",
            new { Status = status, UserId = userId, UserName = userName, Remark = remark, Id = alarmId });

        if (affected == 0) return (false, "该报警已处理过或已自动恢复");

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

        // 模板 Id 与「参数配置」界面保持一致（界面优先、配置文件兜底）
        string templateId = await _weChat.GetTemplateIdAsync();

        int exists = await conn.ExecuteScalarAsync<int>(
            @"SELECT COUNT(1) FROM MON_Subscriber
              WHERE UserId = @UserId AND OpenId = @OpenId AND TemplateId = @TemplateId",
            new { UserId = userId, OpenId = openId, TemplateId = templateId });

        if (exists == 0)
        {
            await conn.ExecuteAsync(
                @"INSERT INTO MON_Subscriber (UserId, OpenId, TemplateId, RemainCount, UpdateTime)
                  VALUES (@UserId, @OpenId, @TemplateId, @Count, NOW())",
                new { UserId = userId, OpenId = openId, TemplateId = templateId, Count = addCount });
        }
        else
        {
            await conn.ExecuteAsync(
                @"UPDATE MON_Subscriber SET RemainCount = RemainCount + @Count, UpdateTime = NOW()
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
