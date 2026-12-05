using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Wsy.Api.Models;
using Wsy.Api.Services;

namespace Wsy.Api.Controllers;

/// <summary>
/// 微信小程序接口。
///
/// 除登录外都需要 JWT：请求头带 Authorization: Bearer {token}。
/// 统一返回 { code, message, data }，和小程序端的请求封装对齐。
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class MiniController : ControllerBase
{
    private readonly MiniService _mini;
    private readonly WeChatService _weChat;
    private readonly ILogger<MiniController> _logger;

    public MiniController(MiniService mini, WeChatService weChat, ILogger<MiniController> logger)
    {
        _mini = mini;
        _weChat = weChat;
        _logger = logger;
    }

    #region 登录

    /// <summary>登录 / 首次绑定。这是唯一不需要 token 的接口。</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login([FromBody] MiniLoginRequest request)
    {
        if (request == null) return Ok(Fail("请求参数不正确"));

        var result = await _mini.LoginAsync(request.Code, request.UserName, request.Password);

        return Ok(new
        {
            code = result.Success ? 0 : (result.NeedBind ? 4010 : 401),
            message = result.Message,
            data = new
            {
                token = result.Token,
                userId = result.UserId,
                realName = result.RealName,
                needBind = result.NeedBind,
                alertLevelId = result.AlertLevelId,
                alertLevelName = result.AlertLevelName,
                alertLevelSort = result.AlertLevelSort
            }
        });
    }

    /// <summary>
    /// 自助注册 / 微信一键登录：没有账号就建一个，有就当成登录。
    /// 内部人员自己上手用，不用管理员先建号。
    /// </summary>
    [HttpPost("register")]
    [AllowAnonymous]
    public async Task<IActionResult> Register([FromBody] MiniRegisterRequest request)
    {
        if (request == null) return Ok(Fail("请求参数不正确"));

        var result = await _mini.SelfRegisterAsync(request.Code, request.RealName);

        return Ok(new
        {
            code = result.Success ? 0 : 401,
            message = result.Message,
            data = new
            {
                token = result.Token,
                userId = result.UserId,
                realName = result.RealName,
                alertLevelId = result.AlertLevelId,
                alertLevelName = result.AlertLevelName,
                alertLevelSort = result.AlertLevelSort
            }
        });
    }

    #endregion

    #region 手机号快捷验证登录

    /// <summary>
    /// 一线人员的主入口：微信手机号快捷验证。
    /// 请求体 { loginCode, phoneCode }：loginCode 来自 wx.login，phoneCode 来自 getPhoneNumber 回调。
    /// </summary>
    [HttpPost("loginByPhone")]
    [AllowAnonymous]
    public async Task<IActionResult> LoginByPhone([FromBody] MiniPhoneLoginRequest request)
    {
        if (request == null) return Ok(Fail("请求参数不正确"));

        var result = await _mini.LoginByPhoneAsync(request.LoginCode, request.PhoneCode);

        return Ok(new
        {
            code = result.Success ? 0 : 401,
            message = result.Message,
            data = new
            {
                token = result.Token,
                userId = result.UserId,
                realName = result.RealName,
                alertLevelId = result.AlertLevelId,
                alertLevelName = result.AlertLevelName,
                alertLevelSort = result.AlertLevelSort
            }
        });
    }

    /// <summary>
    /// 绑定码登录：管理员生成 6 位码，工人小程序输码绑定微信。
    /// 请求体 { loginCode, bindCode }。
    /// </summary>
    [HttpPost("loginByCode")]
    [AllowAnonymous]
    public async Task<IActionResult> LoginByCode([FromBody] MiniCodeLoginRequest request)
    {
        if (request == null) return Ok(Fail("请求参数不正确"));

        var result = await _mini.LoginByCodeAsync(request.LoginCode, request.BindCode);

        return Ok(new
        {
            code = result.Success ? 0 : 401,
            message = result.Message,
            data = new
            {
                token = result.Token,
                userId = result.UserId,
                realName = result.RealName,
                alertLevelId = result.AlertLevelId,
                alertLevelName = result.AlertLevelName,
                alertLevelSort = result.AlertLevelSort
            }
        });
    }

    #endregion

    #region 数据

    /// <summary>首页概览。</summary>
    /// <summary>完善资料：补姓名和手机号（自助注册的号用）。</summary>
    [HttpPost("profile")]
    [Authorize]
    public async Task<IActionResult> UpdateProfile([FromBody] MiniProfileRequest request)
    {
        if (request == null) return Ok(Fail("请求参数不正确"));

        var (ok, message) = await _mini.UpdateProfileAsync(CurrentUserId, request.RealName, request.Phone);

        return Ok(ok ? new { code = 0, message, data = (object)null } : Fail(message));
    }

    [HttpGet("overview")]
    [Authorize]
    public async Task<IActionResult> Overview()
    {
        var data = await _mini.GetOverviewAsync(CurrentUserId);
        return Ok(Ok200(data));
    }

    /// <summary>设备列表（含最新读数）。</summary>
    [HttpGet("devices")]
    [Authorize]
    public async Task<IActionResult> Devices(string keyword, int? areaId)
    {
        var data = await _mini.GetDevicesAsync(keyword, areaId, CurrentUserId);
        return Ok(Ok200(data));
    }

    /// <summary>设备详情。</summary>
    [HttpGet("device/{id:int}")]
    [Authorize]
    public async Task<IActionResult> Device(int id)
    {
        var data = await _mini.GetDeviceDetailAsync(id, CurrentUserId);

        if (data == null) return Ok(Fail("设备不存在"));

        return Ok(Ok200(data));
    }

    /// <summary>历史曲线。</summary>
    [HttpGet("history")]
    [Authorize]
    public async Task<IActionResult> History(int deviceId, int monTypeId, DateTime? beginTime, DateTime? endTime)
    {
        if (deviceId <= 0 || monTypeId <= 0) return Ok(Fail("请选择设备和指标"));

        var data = await _mini.GetHistoryAsync(deviceId, monTypeId, beginTime, endTime, CurrentUserId);
        return Ok(Ok200(data));
    }

    #endregion

    #region 报警

    /// <summary>报警列表。status 不传表示全部；deviceId 不传表示全部设备。</summary>
    [HttpGet("alarms")]
    [Authorize]
    public async Task<IActionResult> Alarms(int? status, int pageIndex = 1, int pageSize = 20, int? deviceId = null)
    {
        var data = await _mini.GetAlarmsAsync(status, pageIndex, pageSize, CurrentUserId, deviceId);
        return Ok(Ok200(data));
    }

    /// <summary>报警详情。订阅消息点进来时按 Id 展示那一条；看不到的设备按“不存在”返回。</summary>
    [HttpGet("alarm/{id:int}")]
    [Authorize]
    public async Task<IActionResult> AlarmDetail(int id)
    {
        if (id <= 0) return Ok(Fail("参数不正确"));

        var data = await _mini.GetAlarmAsync(id, CurrentUserId);
        if (data == null) return Ok(Fail("报警不存在，或没有查看权限"));

        return Ok(Ok200(data));
    }

    /// <summary>处理报警。</summary>
    [HttpPost("alarm/handle")]
    [Authorize]
    public async Task<IActionResult> HandleAlarm([FromBody] MiniHandleAlarmRequest request)
    {
        if (request == null || request.AlarmId <= 0) return Ok(Fail("参数不正确"));

        int userId = CurrentUserId;
        string userName = CurrentRealName;

        var (success, message) = await _mini.HandleAlarmAsync(request.AlarmId, userId, userName, request.Status, request.Remark);

        return Ok(new
        {
            code = success ? 0 : -1,
            message,
            data = (object)null
        });
    }

    #endregion

    #region 订阅

    /// <summary>
    /// 记录订阅消息授权。小程序端在用户点「允许」后调用。
    /// 只传次数即可，openId 由服务端按当前用户查。
    /// </summary>
    [HttpPost("subscribe")]
    [Authorize]
    public async Task<IActionResult> Subscribe([FromBody] MiniSubscribeRequest request)
    {
        int addCount = request == null || request.Count <= 0 ? 1 : request.Count;

        var (success, message) = await _mini.SaveSubscribeAsync(CurrentUserId, addCount);

        return Ok(new
        {
            code = success ? 0 : -1,
            message,
            data = (object)null
        });
    }

    /// <summary>
    /// 告知小程序端：服务端是否配好微信参数、订阅消息模板 Id 是什么。
    /// 小程序要用模板 Id 才能调 wx.requestSubscribeMessage。
    /// </summary>
    [HttpGet("config")]
    [AllowAnonymous]
    public async Task<IActionResult> Config()
    {
        // 配置来自「参数配置」界面（SYS_Config），读不到回落 appsettings
        return Ok(Ok200(new
        {
            wechatConfigured = await _weChat.IsConfiguredAsync(),
            subscribeTemplateId = await _weChat.GetTemplateIdAsync(),
            pushEnabledByDefault = false
        }));
    }

    #endregion

    #region 工具

    private int CurrentUserId
    {
        get
        {
            var claim = User.FindFirst(ClaimTypes.NameIdentifier) ?? User.FindFirst("nameid");
            return claim != null && int.TryParse(claim.Value, out int id) ? id : 0;
        }
    }

    private string CurrentRealName
    {
        get
        {
            var claim = User.FindFirst("realName") ?? User.FindFirst(ClaimTypes.Name);
            return claim == null ? "" : claim.Value;
        }
    }

    private static object Ok200(object data)
    {
        return new { code = 0, message = "ok", data };
    }

    private static object Fail(string message)
    {
        return new { code = -1, message, data = (object)null };
    }

    #endregion
}
