using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Wsy.Api.Data;
using Wsy.Api.Services;

var builder = WebApplication.CreateBuilder(args);

// 加这一行后，同一个 exe 既能 dotnet run 跑控制台，也能用 sc.exe 装成 Windows 服务。
// 服务模式下会把内容根目录自动指向 exe 所在目录，appsettings.json 才找得到。
builder.Host.UseWindowsService(options =>
{
    options.ServiceName = "WsyCollectorApi";
});

builder.Services.AddControllers();

// 现场传感器网关大多只认 HTTP 200，格式不对也要回 200 + success:false，
// 否则网关会把 400 当成"发送失败"反复重试。参数为空/格式错的判断在 action 里自己做。
builder.Services.Configure<Microsoft.AspNetCore.Mvc.ApiBehaviorOptions>(options =>
{
    options.SuppressModelStateInvalidFilter = true;
});

builder.Services.AddSingleton<DbConnectionFactory>();
builder.Services.AddHttpClient();

// WeChatService 必须是单例：它内部缓存 access_token，
// 而且后台推送任务（单例）要依赖它，Scoped 会触发生命周期校验错误。
builder.Services.AddSingleton<WeChatService>();

builder.Services.AddScoped<CollectService>();
builder.Services.AddScoped<MiniService>();

// 定时任务（在线判定 / 数据清理 / 报警推送）放在独立的 Wsy.Job 里，
// 本服务只负责接口，职责单一，也避免两个进程重复跑同一批定时逻辑。

// JWT：小程序的登录态
var jwtSecret = builder.Configuration["Jwt:Secret"] ?? "wsy-default-secret-please-change-it-32chars";
var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "Wsy.Api";
var jwtAudience = builder.Configuration["Jwt:Audience"] ?? "Wsy.MiniProgram";

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtIssuer,
            ValidAudience = jwtAudience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret)),
            ClockSkew = TimeSpan.FromMinutes(5)
        };

        // 小程序端把 token 放 Authorization: Bearer xxx
        options.Events = new JwtBearerEvents
        {
            OnChallenge = context =>
            {
                context.HandleResponse();
                context.Response.StatusCode = 401;
                context.Response.ContentType = "application/json; charset=utf-8";
                return context.Response.WriteAsync("{\"code\":401,\"message\":\"登录已过期，请重新登录\"}");
            }
        };
    });

builder.Services.AddAuthorization();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "环境监测接口服务",
        Version = "v1",
        Description = "传感器数据接入（/api/BoxData）与微信小程序接口（/api/Mini）"
    });

    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Description = "小程序登录后拿到 token，填在这里：Bearer {token}",
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.ApiKey,
        Scheme = "Bearer"
    });

    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            Array.Empty<string>()
        }
    });

    // 采集接口收的是 JsonElement，Swashbuckle 推断不出字段，
    // 这里补一份带示例的 schema，否则页面里只会显示一个 "string" 输入框。
    options.OperationFilter<Wsy.Api.Swagger.BoxDataSchemaFilter>();
});

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy => policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod());
});

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "环境监测接口 v1");
    c.RoutePrefix = "swagger";
});

app.UseCors("AllowAll");
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

// 根路径给个友好提示，避免运维访问 8899 看到 404 以为服务没起来
app.MapGet("/", () => Results.Json(new
{
    service = "Wsy.Api",
    status = "running",
    endpoints = new
    {
        collect = "POST /api/BoxData",
        mini = "/api/Mini/*",
        swagger = "/swagger"
    }
}));

app.Run();
