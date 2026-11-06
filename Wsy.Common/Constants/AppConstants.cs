using System;
using System.Collections.Generic;

namespace Wsy.Common.Constants
{
    /// <summary>
    /// 全局常量定义。凡是页面、Cookie、配置键都从这里取，避免散落魔法字符串。
    /// </summary>
    public static class AppConstants
    {
        #region 会话与 Cookie

        /// <summary>登录用户 Id 的 Cookie 名</summary>
        public const string CookieUserId = "wsy_user_id";

        /// <summary>登录用户名的 Cookie 名</summary>
        public const string CookieUserName = "wsy_user_name";

        /// <summary>登录用户真实姓名的 Cookie 名</summary>
        public const string CookieRealName = "wsy_real_name";

        /// <summary>登录票据（防篡改签名）的 Cookie 名</summary>
        public const string CookieTicket = "wsy_ticket";

        /// <summary>左侧菜单折叠状态的 Cookie 名</summary>
        public const string CookieLeftMenuClass = "leftMenuClass";

        /// <summary>验证码的 Session 键</summary>
        public const string SessionCaptcha = "wsy_captcha";

        #endregion

        #region 配置键

        /// <summary>配置文件里连接字符串的名称</summary>
        public const string ConnStringName = "WsyDb";

        #endregion

        #region 业务枚举值

        /// <summary>启用</summary>
        public const int StatusEnabled = 1;

        /// <summary>禁用</summary>
        public const int StatusDisabled = 0;

        /// <summary>菜单节点类型：菜单</summary>
        public const int MenuTypeMenu = 1;

        /// <summary>菜单节点类型：按钮/操作权限</summary>
        public const int MenuTypeButton = 2;

        /// <summary>设备在线</summary>
        public const int DeviceOnline = 1;

        /// <summary>设备离线</summary>
        public const int DeviceOffline = 0;

        /// <summary>报警未处理</summary>
        public const int AlarmUnhandled = 0;

        /// <summary>报警已处理</summary>
        public const int AlarmHandled = 1;

        /// <summary>报警已忽略</summary>
        public const int AlarmIgnored = 2;

        #endregion

        #region 监测数据类型

        /// <summary>数值型（温度、湿度、PM2.5 等）</summary>
        public const int MonDataTypeNumber = 1;

        /// <summary>开关型（0/1 状态量）</summary>
        public const int MonDataTypeSwitch = 2;

        #endregion

        #region 分页

        /// <summary>默认每页条数</summary>
        public const int DefaultPageSize = 20;

        /// <summary>看板/接口一次返回的最大行数</summary>
        public const int MaxQueryRows = 2000;

        #endregion

        /// <summary>
        /// 顶部导航默认图标（Bootstrap Icons 类名），新增菜单时下拉可选。
        /// </summary>
        public static readonly IReadOnlyList<string> MenuIconPresets = new List<string>
        {
            "bi-speedometer2", "bi-cpu", "bi-thermometer-half", "bi-hdd-network",
            "bi-diagram-3", "bi-bell", "bi-file-earmark-excel", "bi-people",
            "bi-shield-lock", "bi-gear", "bi-building", "bi-list-check"
        };
    }
}
