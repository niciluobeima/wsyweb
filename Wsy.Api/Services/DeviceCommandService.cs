using Dapper;
using Wsy.Api.Data;

namespace Wsy.Api.Services;

/// <summary>
/// 设备指令：设备上报时取走一条待执行指令，执行完回执。
///
/// 用 Dapper 手写 SQL，和采集接口保持一致（不引 EF）—— 这里每次上报都要碰一下，
/// 走 ORM 的实体跟踪没有必要。
///
/// 表结构见 DBScript/5.Data/016_DeviceCommand_mysql.sql，
/// 上报方（硬件）看的协议见 docs/设备指令对接说明.md。
/// </summary>
public class DeviceCommandService
{
    private readonly DbConnectionFactory _db;
    private readonly ILogger<DeviceCommandService> _logger;

    public DeviceCommandService(DbConnectionFactory db, ILogger<DeviceCommandService> logger)
    {
        _db = db;
        _logger = logger;
    }

    /// <summary>指令行，字段名和 SQL 列一一对应，Dapper 直接映射。</summary>
    public class CommandRow
    {
        public long Id { get; set; }

        /// <summary>setv = 固定显示值，clear = 恢复实测</summary>
        public string CommandType { get; set; } = "";

        /// <summary>原样下发的值，setv 时形如 "25.5|60.0"</summary>
        public string? Payload { get; set; }

        /// <summary>有效秒数，设备从收到那一刻开始计时</summary>
        public int TtlSeconds { get; set; }
    }

    /// <summary>
    /// 取一条待执行指令，取走即标记「已下发」。
    ///
    /// 只发一次是刻意的：设备每次上报都会来问，如果同一条指令反复下发，
    /// 设备会不停重置显示值，而管理员根本没再操作。
    /// 没取走就过期、或取走了没回执，后台列表里都看得出来。
    /// </summary>
    public async Task<CommandRow?> TakeAsync(string deviceNo)
    {
        if (string.IsNullOrWhiteSpace(deviceNo)) return null;

        using var conn = _db.Create();
        using var tran = conn.BeginTransaction();

        try
        {
            // 先把过期的标掉，否则一条老指令会一直占着「待取」的位置，
            // 后面新下发的指令永远排不上（设备只取最早那条）。
            await conn.ExecuteAsync(
                @"UPDATE MON_DeviceCommand
                  SET Status = 3, AckResult = '超过有效期仍未执行'
                  WHERE DeviceNo = @No AND Status = 0
                    AND DATE_ADD(CreateTime, INTERVAL TtlSeconds SECOND) < NOW()",
                new { No = deviceNo }, tran);

            // FOR UPDATE：同一台设备并发上报时，保证只有一条请求能拿到这条指令
            var row = await conn.QueryFirstOrDefaultAsync<CommandRow>(
                @"SELECT Id, CommandType, Payload, TtlSeconds
                  FROM MON_DeviceCommand
                  WHERE DeviceNo = @No AND Status = 0
                  ORDER BY Id ASC
                  LIMIT 1
                  FOR UPDATE",
                new { No = deviceNo }, tran);

            if (row == null)
            {
                tran.Commit();
                return null;
            }

            await conn.ExecuteAsync(
                "UPDATE MON_DeviceCommand SET Status = 1, DispatchTime = NOW() WHERE Id = @Id",
                new { Id = row.Id }, tran);

            tran.Commit();

            _logger.LogInformation("设备 {DeviceNo} 取走指令 {Id}：{Type} {Payload}",
                deviceNo, row.Id, row.CommandType, row.Payload);

            return row;
        }
        catch
        {
            tran.Rollback();
            throw;
        }
    }

    /// <summary>
    /// 设备执行完回执。成功置为「已回执」；失败保持「已下发」但记下 AcakTime 和原因，
    /// 后台据此能区分「没取走」「取走了没执行成功」「执行成功」三种情况。
    /// </summary>
    public async Task<bool> AckAsync(string deviceNo, long id, bool ok, string? message)
    {
        if (string.IsNullOrWhiteSpace(deviceNo) || id <= 0) return false;

        using var conn = _db.Create();

        string result = ok ? "执行成功" : "执行失败";
        if (!string.IsNullOrWhiteSpace(message))
        {
            result += "：" + message.Trim();
        }
        if (result.Length > 100) result = result.Substring(0, 100);

        int affected = await conn.ExecuteAsync(
            @"UPDATE MON_DeviceCommand
              SET Status = @Status, AckTime = NOW(), AckResult = @Result
              WHERE Id = @Id AND DeviceNo = @No AND Status IN (0, 1)",
            new
            {
                Status = ok ? 2 : 1,
                Result = result,
                Id = id,
                No = deviceNo
            });

        return affected > 0;
    }
}
