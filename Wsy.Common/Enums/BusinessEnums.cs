using System.ComponentModel;

namespace Wsy.Common.Enums
{
    /// <summary>监测数据类型。决定页面怎么显示、报警怎么判。</summary>
    public enum MonDataType
    {
        [Description("数值")]
        Number = 1,

        [Description("开关量")]
        Switch = 2
    }

    /// <summary>报警级别。</summary>
    public enum AlarmLevel
    {
        [Description("提示")]
        Info = 1,

        [Description("警告")]
        Warning = 2,

        [Description("严重")]
        Critical = 3
    }

    /// <summary>报警处理状态。</summary>
    public enum AlarmStatus
    {
        [Description("未处理")]
        Unhandled = 0,

        [Description("已处理")]
        Handled = 1,

        [Description("已忽略")]
        Ignored = 2
    }

    /// <summary>推送通道。</summary>
    public enum PushChannel
    {
        [Description("小程序订阅消息")]
        MiniProgram = 1,

        [Description("企业微信机器人")]
        WeCom = 2,

        [Description("仅站内")]
        None = 0
    }

    /// <summary>推送结果。</summary>
    public enum PushStatus
    {
        [Description("待推送")]
        Pending = 0,

        [Description("成功")]
        Success = 1,

        [Description("失败")]
        Failed = 2,

        [Description("跳过")]
        Skipped = 3
    }
}
