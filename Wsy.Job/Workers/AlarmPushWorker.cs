using Dapper;
using Wsy.Job.Data;
using Wsy.Job.Services;

namespace Wsy.Job.Workers;

/// <summary>
/// 报警推送任务。
///
/// 和采集接口解耦：采集只管入库（快），推送在这里扫表完成。
/// 好处是微信接口超时/限流不会拖慢传感器上报，推送失败下轮还能重试。
///
/// 流程：
///   1. 扫 PushStatus=0 且是最近产生的报警
///   2. 检查总开关 Alarm.PushEnabled
///   3. 找有剩余授权次数的订阅用户（MON_Subscriber.RemainCount > 0）
///   4. 逐条发订阅消息，扣次数、写推送日志、更新报警推送状态
/// </summary>
public class AlarmPushWorker : BackgroundService
{
    private readonly DbConnectionFactory _db;
    private readonly WeChatService _weChat;
    private readonly WeComService _weCom;
    private readonly IConfiguration _config;
    private readonly ILogger<AlarmPushWorker> _logger;

    public AlarmPushWorker(
        DbConnectionFactory db,
        WeChatService weChat,
        WeComService weCom,
        IConfiguration config,
        ILogger<AlarmPushWorker> logger)
    {
        _db = db;
        _weChat = weChat;
        _weCom = weCom;
        _config = config;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(20), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunOnceAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "报警推送任务异常");
            }

            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        }
    }

    private async Task RunOnceAsync()
    {
        using var conn = _db.Create();

        bool enabled = await ReadSwitchAsync(conn);
        if (!enabled) return;

        // 优先走企业微信群机器人：只需 Webhook，不依赖小程序订阅，配置到位就能发
        string webhook = await ReadWebhookAsync(conn);
        bool useWeCom = !string.IsNullOrWhiteSpace(webhook);

        if (!useWeCom && !_weChat.IsConfigured)
        {
            // 两条通道都没配：把待推送的标记为「跳过」，避免任务一直扫同一批。
            // PushStatus：0 待推 / 1 成功 / 2 失败 / 3 跳过
            await conn.ExecuteAsync(
                @"UPDATE MON_Alarm SET PushStatus = 3
                  WHERE PushStatus = 0 AND AlarmTime >= DATEADD(HOUR, -24, GETDATE())");
            return;
        }

        // 只处理最近 1 小时的，积压太久的没推送价值
        var alarms = (await conn.QueryAsync(@"
SELECT TOP 20 a.Id, a.AlarmContent, a.AlarmLevel, a.AlarmTime,
       d.DeviceName, ISNULL(t.TypeName, '') AS TypeName, ISNULL(ar.AreaName, '') AS AreaName
FROM MON_Alarm a
INNER JOIN MON_Device d ON d.Id = a.DeviceId
LEFT JOIN MON_Type t ON t.Id = a.MonTypeId
LEFT JOIN MON_Area ar ON ar.Id = d.AreaId
WHERE a.PushStatus = 0
  AND a.Status = 0
  AND a.AlarmTime >= DATEADD(HOUR, -1, GETDATE())
ORDER BY a.Id")).ToList();

        if (alarms.Count == 0) return;

        // 配了 Webhook 就走群机器人，一条报警发一次群消息，不需要订阅者
        if (useWeCom)
        {
            await PushToWeComAsync(conn, webhook, alarms);
            return;
        }

        var subscribers = (await conn.QueryAsync(
            "SELECT UserId, OpenId, TemplateId FROM MON_Subscriber WHERE RemainCount > 0")).ToList();

        string page = _config["MiniProgram:AlarmPage"] ?? "pages/alarm/detail";

        foreach (var alarm in alarms)
        {
            int alarmId = (int)alarm.Id;
            string title = $"{alarm.AreaName}{alarm.DeviceName}报警";
            string content = (string)alarm.AlarmContent ?? "";
            string timeText = ((DateTime)alarm.AlarmTime).ToString("yyyy-MM-dd HH:mm");

            if (subscribers.Count == 0)
            {
                await conn.ExecuteAsync("UPDATE MON_Alarm SET PushStatus = 3 WHERE Id = @Id", new { Id = alarmId });
                continue;
            }

            bool anySuccess = false;

            foreach (var sub in subscribers)
            {
                string openId = (string)sub.OpenId;

                var (success, message) = await _weChat.SendAlarmSubscribeAsync(openId, title, content, timeText, page);

                await conn.ExecuteAsync(@"
INSERT INTO MON_PushLog (AlarmId, UserId, OpenId, Channel, Status, Message, CreateTime)
VALUES (@AlarmId, @UserId, @OpenId, 1, @Status, @Message, GETDATE())",
                    new
                    {
                        AlarmId = alarmId,
                        UserId = (int)sub.UserId,
                        OpenId = openId,
                        Status = success ? 1 : 2,
                        Message = message
                    });

                if (success)
                {
                    anySuccess = true;

                    // 一次性订阅：推一条扣一次
                    await conn.ExecuteAsync(@"
UPDATE MON_Subscriber
SET RemainCount = CASE WHEN RemainCount > 0 THEN RemainCount - 1 ELSE 0 END,
    UpdateTime = GETDATE()
WHERE UserId = @UserId AND OpenId = @OpenId",
                        new { UserId = (int)sub.UserId, OpenId = openId });
                }
            }

            await conn.ExecuteAsync(
                "UPDATE MON_Alarm SET PushStatus = @Status WHERE Id = @Id",
                new { Status = anySuccess ? 1 : 2, Id = alarmId });
        }

        _logger.LogInformation("报警推送：本轮处理 {Count} 条，订阅人 {Users} 个", alarms.Count, subscribers.Count);
    }

    /// <summary>发群机器人：每条报警一条文本，成功与否都写推送日志。</summary>
    private async Task PushToWeComAsync(System.Data.IDbConnection conn, string webhook, dynamic alarms)
    {
        int ok = 0, fail = 0;

        foreach (var alarm in alarms)
        {
            int alarmId = (int)alarm.Id;
            string title = $"{alarm.AreaName}{alarm.DeviceName}报警";
            string content = (string)alarm.AlarmContent ?? "";
            string typeName = (string)alarm.TypeName ?? "";
            string timeText = ((DateTime)alarm.AlarmTime).ToString("yyyy-MM-dd HH:mm:ss");

            string text = $"【环境监测报警】\n"
                        + $"位置：{title}\n"
                        + (string.IsNullOrEmpty(typeName) ? "" : $"指标：{typeName}\n")
                        + $"内容：{content}\n"
                        + $"时间：{timeText}";

            var (success, message) = await _weCom.SendTextAsync(webhook, text);

            await conn.ExecuteAsync(@"
INSERT INTO MON_PushLog (AlarmId, UserId, OpenId, Channel, Status, Message, CreateTime)
VALUES (@AlarmId, 0, '', 2, @Status, @Message, GETDATE())",
                new
                {
                    AlarmId = alarmId,
                    Status = success ? 1 : 2,
                    Message = message
                });

            await conn.ExecuteAsync("UPDATE MON_Alarm SET PushStatus = @Status WHERE Id = @Id",
                new { Status = success ? 1 : 2, Id = alarmId });

            if (success) ok++; else fail++;
        }

        _logger.LogInformation("报警推送（企业微信）：成功 {Ok} 条，失败 {Fail} 条", ok, fail);
    }

    /// <summary>读企业微信 Webhook：优先 SYS_Config（界面可改），读不到回落 appsettings。</summary>
    private async Task<string> ReadWebhookAsync(System.Data.IDbConnection conn)
    {
        try
        {
            string raw = await conn.ExecuteScalarAsync<string>(
                "SELECT ConfigValue FROM SYS_Config WHERE ConfigKey = 'Push.WeComWebhook'");

            if (!string.IsNullOrWhiteSpace(raw)) return raw.Trim();
        }
        catch
        {
            // 读不到就走 appsettings
        }

        return (_config["Alarm:WeComWebhook"] ?? "").Trim();
    }

    private async Task<bool> ReadSwitchAsync(System.Data.IDbConnection conn)
    {
        try
        {
            string raw = await conn.ExecuteScalarAsync<string>(
                "SELECT ConfigValue FROM SYS_Config WHERE ConfigKey = 'Alarm.PushEnabled'");

            if (!string.IsNullOrWhiteSpace(raw) && bool.TryParse(raw, out bool value)) return value;
        }
        catch
        {
            // 读不到就走 appsettings
        }

        return _config.GetValue<bool?>("Alarm:PushEnabled") ?? false;
    }
}
