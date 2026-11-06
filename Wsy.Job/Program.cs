using Wsy.Job.Data;
using Wsy.Job.Services;
using Wsy.Job.Workers;

var builder = Host.CreateApplicationBuilder(args);

// 装成 Windows 服务时用这个服务名：sc.exe create WsyMonitorJob ...
builder.Services.AddWindowsService(options =>
{
    options.ServiceName = "WsyMonitorJob";
});

// 服务模式下控制台不可见，日志同时写 Windows 事件查看器
builder.Logging.AddEventLog(settings =>
{
    settings.SourceName = "WsyMonitorJob";
    settings.LogName = "Application";
});

builder.Services.AddSingleton<DbConnectionFactory>();
builder.Services.AddHttpClient();
builder.Services.AddSingleton<WeChatService>();
builder.Services.AddSingleton<WeComService>();

builder.Services.AddHostedService<DeviceStatusWorker>();
builder.Services.AddHostedService<DataCleanupWorker>();
builder.Services.AddHostedService<AlarmPushWorker>();

var host = builder.Build();
host.Run();
