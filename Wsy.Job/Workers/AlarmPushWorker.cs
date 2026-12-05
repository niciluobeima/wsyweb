using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using Wsy.Common.Helper;
using Wsy.Job.Data;
using Wsy.Job.Hosting;
using Wsy.Job.Services;

namespace Wsy.Job.Workers;

/// <summary>
/// 报警推送任务（按层级逐级升级）。
///
/// 和采集接口解耦：采集只管入库（快），推送在这里扫表完成。
/// 好处是微信接口超时/限流不会拖慢传感器上报，推送失败下轮还能重试。
///
/// 规则（层级取自 SYS_AlertLevel，界面「系统设置 → 报警层级」可改间隔）：
///   1. 新报警先推给排序最小的一级（默认 L1 工作人员）
///   2. 该级在 EscalateMinutes 分钟内没人处理（Status 仍是 0），推给下一级
///   3. 最后一层 EscalateMinutes = 0，推到它就停
///   4. 任意一级点了「处理」，Status 变成 1，这条报警立刻停止升级
///      （数值回到正常范围、被系统自动恢复成 3 的，同样不再推送）
///   5. 某一级一个人都没有（没挂层级 / 没订阅），照样记「已推本级」，
///      等间隔到了再往上升，避免一条报警瞬间穿过所有层级
///
/// 状态字段：
///   MON_Alarm.PushStatus    0 待推 / 1 推成功 / 2 推失败 / 3 本级无人
///   MON_Alarm.NotifyLevelId 已推到哪一级（null = 还没推过）
///   MON_Alarm.NotifyTime    本级推送时间，用来算升级间隔
/// </summary>
public class AlarmPushWorker : LoopWorker
{
    private readonly DbConnectionFactory _db;
    private readonly WeChatService _weChat;

    /// <summary>只处理最近这么多天还没处理的报警，再老的没推送价值</summary>
    private const int LookbackDays = 7;

    /// <summary>每轮最多处理多少条，防止积压时一轮跑太久</summary>
    private const int BatchSize = 50;

    public AlarmPushWorker(DbConnectionFactory db, WeChatService weChat) : base(db)
    {
        _db = db;
        _weChat = weChat;
    }

    protected override string Name => "报警推送";

    /// <summary>启动等 20 秒，等采集接口先把在线状态和数据写热</summary>
    protected override TimeSpan InitialDelay => TimeSpan.FromSeconds(20);

    protected override async Task<TimeSpan> RunOnceAsync()
    {
        await PushAsync();

        // 30 秒一轮：报警要尽快触达，比其它任务都短
        return TimeSpan.FromSeconds(30);
    }

    private async Task PushAsync()
    {
        using var conn = _db.Create();

        bool enabled = await ReadSwitchAsync(conn);
        if (!enabled) return;

        // 层级表：谁先收、本级等多久升级，全部来自这里
        var levels = (await conn.QueryAsync<LevelRow>(
            @"SELECT Id, LevelName, SortOrder, EscalateMinutes
              FROM SYS_AlertLevel
              WHERE Enabled = 1
              ORDER BY SortOrder")).ToList();

        if (levels.Count == 0)
        {
            LogHelper.Warn(Name, "没有启用任何报警层级，跳过");
            return;
        }

        if (!await _weChat.IsConfiguredAsync())
        {
            // 小程序订阅消息没配：把待推送的标记成「跳过」，避免任务一直扫同一批。
            // PushStatus：0 待推 / 1 成功 / 2 失败 / 3 跳过
            await conn.ExecuteAsync(
                @"UPDATE MON_Alarm SET PushStatus = 3
                  WHERE PushStatus = 0 AND AlarmTime >= DATE_ADD(NOW(), INTERVAL -1 DAY)");
            return;
        }

        // 未处理 + 回溯窗口内的报警。已推到最后一层的靠 ResolveNextLevel 返回 null 跳过
        var alarms = (await conn.QueryAsync<AlarmRow>(
            @"SELECT a.Id, a.AlarmContent, a.AlarmLevel, a.AlarmTime, a.NotifyLevelId, a.NotifyTime,
                     d.DeviceName, IFNULL(t.TypeName, '') AS TypeName, IFNULL(ar.AreaName, '') AS AreaName
              FROM MON_Alarm a
              INNER JOIN MON_Device d ON d.Id = a.DeviceId
              LEFT JOIN MON_Type t ON t.Id = a.MonTypeId
              LEFT JOIN MON_Area ar ON ar.Id = d.AreaId
              WHERE a.Status = 0
                AND a.AlarmTime >= DATE_ADD(NOW(), INTERVAL -@Days DAY)
              ORDER BY a.Id
              LIMIT @Take",
            new { Days = LookbackDays, Take = BatchSize })).ToList();

        if (alarms.Count == 0) return;

        string page = AppSettings.GetString("MiniProgram:AlarmPage");
        if (string.IsNullOrWhiteSpace(page)) page = "pages/alarm/index";

        var now = DateTime.Now;
        int pushed = 0, escalated = 0, skipped = 0;

        foreach (var alarm in alarms)
        {
            // 这条报警这轮该推给哪一级
            LevelRow next = ResolveNextLevel(levels, alarm, now);
            if (next == null)
            {
                skipped++;
                continue;
            }

            string title = $"{alarm.AreaName}{alarm.DeviceName}报警";
            string content = alarm.AlarmContent ?? "";
            string timeText = alarm.AlarmTime.ToString("yyyy-MM-dd HH:mm");

            // 点通知直接落到这一条报警上；配置里指向列表页时，多带的 id 参数不影响列表
            string alarmPage = page + (page.Contains('?') ? "&" : "?") + "id=" + alarm.Id;

            var receivers = (await conn.QueryAsync<ReceiverRow>(
                @"SELECT u.Id AS UserId, IFNULL(u.RealName, u.UserName) AS UserName, s.OpenId
                  FROM SYS_User u
                  INNER JOIN MON_Subscriber s ON s.UserId = u.Id
                  WHERE u.AlertLevelId = @LevelId
                    AND u.Status = 1
                    AND IFNULL(s.OpenId, '') <> ''
                  ORDER BY u.Id",
                new { LevelId = next.Id })).ToList();

            int okCount = 0, failCount = 0;

            foreach (var r in receivers)
            {
                var (success, message) = await _weChat.SendAlarmSubscribeAsync(
                    r.OpenId, title, content, timeText, alarmPage);

                await conn.ExecuteAsync(
                    @"INSERT INTO MON_PushLog (AlarmId, UserId, OpenId, Channel, Status, Message, CreateTime)
                      VALUES (@AlarmId, @UserId, @OpenId, 1, @Status, @Message, NOW())",
                    new
                    {
                        AlarmId = alarm.Id,
                        UserId = r.UserId,
                        OpenId = r.OpenId,
                        Status = success ? 1 : 2,
                        Message = $"【{next.LevelName}】{message}"
                    });

                if (success)
                {
                    okCount++;

                    // 一次性订阅：推一条扣一次
                    await conn.ExecuteAsync(
                        @"UPDATE MON_Subscriber
                          SET RemainCount = CASE WHEN RemainCount > 0 THEN RemainCount - 1 ELSE 0 END,
                              UpdateTime = NOW()
                          WHERE UserId = @UserId AND OpenId = @OpenId",
                        new { r.UserId, r.OpenId });
                }
                else
                {
                    failCount++;
                }
            }

            // PushStatus：有人收到=1；都失败=2；这一级压根没人=3
            int pushStatus = receivers.Count == 0 ? 3 : (okCount > 0 ? 1 : 2);

            // 不管发没发出去，都记「已推到这一级 + 时间」，等间隔到了才允许升级
            await conn.ExecuteAsync(
                @"UPDATE MON_Alarm
                  SET PushStatus = @PushStatus, NotifyLevelId = @LevelId, NotifyTime = NOW()
                  WHERE Id = @Id",
                new { PushStatus = pushStatus, LevelId = next.Id, Id = alarm.Id });

            if (alarm.NotifyLevelId.HasValue) escalated++; else pushed++;

            LogHelper.Info(Name,
                "报警 " + alarm.Id + " 推送第 " + next.SortOrder + " 级（" + next.LevelName + "）："
                + "成功 " + okCount + "，失败 " + failCount
                + (receivers.Count == 0 ? "，本级无人" : ""));
        }

        LogHelper.Info(Name,
            "本轮完成：首推 " + pushed + " 条，升级 " + escalated + " 条，无需推送 " + skipped + " 条");
    }

    /// <summary>
    /// 算这条报警现在该推给哪一级。返回 null 表示这轮不用推。
    /// </summary>
    private static LevelRow ResolveNextLevel(List<LevelRow> levels, AlarmRow alarm, DateTime now)
    {
        // 还没推过：从第一级开始
        if (!alarm.NotifyLevelId.HasValue) return levels[0];

        var current = levels.FirstOrDefault(x => x.Id == alarm.NotifyLevelId.Value);

        // 层级被停用或删掉了：从头再来一遍，别让报警卡死
        if (current == null) return levels[0];

        // 最后一层（EscalateMinutes = 0）：推到这就停
        if (current.EscalateMinutes <= 0) return null;

        // 本级还没等够时间
        if (alarm.NotifyTime.HasValue
            && (now - alarm.NotifyTime.Value).TotalMinutes < current.EscalateMinutes)
        {
            return null;
        }

        // 排序在当前级之后的第一个启用层级
        return levels.Where(x => x.SortOrder > current.SortOrder)
                     .OrderBy(x => x.SortOrder)
                     .FirstOrDefault();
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

        return AppSettings.GetValue("Alarm:PushEnabled", false);
    }

    private class LevelRow
    {
        public int Id { get; set; }
        public string LevelName { get; set; }
        public int SortOrder { get; set; }
        public int EscalateMinutes { get; set; }
    }

    private class AlarmRow
    {
        public int Id { get; set; }
        public string AlarmContent { get; set; }
        public int AlarmLevel { get; set; }
        public DateTime AlarmTime { get; set; }
        public int? NotifyLevelId { get; set; }
        public DateTime? NotifyTime { get; set; }
        public string DeviceName { get; set; }
        public string TypeName { get; set; }
        public string AreaName { get; set; }
    }

    private class ReceiverRow
    {
        public int UserId { get; set; }
        public string UserName { get; set; }
        public string OpenId { get; set; }
    }
}
