namespace Wsy.Api.Models;

/// <summary>小程序登录请求。</summary>
public class MiniLoginRequest
{
    /// <summary>wx.login 拿到的 code（配了 AppId 才需要）</summary>
    public string Code { get; set; }

    /// <summary>后台账号，首次绑定时必填</summary>
    public string UserName { get; set; }

    /// <summary>后台密码，首次绑定时必填</summary>
    public string Password { get; set; }
}

/// <summary>小程序手机号快捷验证登录请求。</summary>
public class MiniPhoneLoginRequest
{
    /// <summary>wx.login 拿到的 code，用来换 openid</summary>
    public string LoginCode { get; set; }

    /// <summary>getPhoneNumber 回调里的 code，用来换手机号</summary>
    public string PhoneCode { get; set; }
}

/// <summary>小程序绑定码登录请求。</summary>
public class MiniCodeLoginRequest
{
    /// <summary>wx.login 拿到的 code</summary>
    public string LoginCode { get; set; }

    /// <summary>管理员生成的 6 位绑定码</summary>
    public string BindCode { get; set; }
}

/// <summary>小程序登录结果。</summary>
/// <summary>完善资料请求：自助注册后用小程序补姓名和手机号。</summary>
public class MiniProfileRequest
{
    public string RealName { get; set; }

    public string Phone { get; set; }
}

/// <summary>自助注册请求：微信里第一次打开时调用。</summary>
public class MiniRegisterRequest
{
    /// <summary>wx.login 拿到的 code</summary>
    public string Code { get; set; }

    /// <summary>用户填的名字（可选），不填默认「微信用户」</summary>
    public string RealName { get; set; }
}

public class MiniLoginResult
{
    public bool Success { get; set; }

    public string Message { get; set; }

    public string Token { get; set; }

    public int UserId { get; set; }

    public string RealName { get; set; }

    /// <summary>报警层级 Id，null 表示该用户不接收报警推送</summary>
    public int? AlertLevelId { get; set; }

    /// <summary>报警层级名称，如「工作人员」；小程序上显示「当前身份」用</summary>
    public string AlertLevelName { get; set; }

    /// <summary>层级顺序号，越小越先收到报警</summary>
    public int? AlertLevelSort { get; set; }

    /// <summary>true 表示需要用户补账号密码做首次绑定</summary>
    public bool NeedBind { get; set; }
}

/// <summary>处理报警请求。</summary>
public class MiniHandleAlarmRequest
{
    public int AlarmId { get; set; }

    /// <summary>1 已处理 / 2 忽略</summary>
    public int Status { get; set; }

    public string Remark { get; set; }
}

/// <summary>订阅授权请求。</summary>
public class MiniSubscribeRequest
{
    public string OpenId { get; set; }

    /// <summary>本次授权增加的推送次数</summary>
    public int Count { get; set; }
}
