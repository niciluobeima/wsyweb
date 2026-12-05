using System;

namespace Wsy.Common.DtoModel
{
    /// <summary>
    /// 小程序订阅用户（MON_Subscriber 关联 SYS_User）。
    ///
    /// 为什么需要这个界面：用户在小程序里点"订阅报警通知"后，
    /// 微信只给一次推送额度（RemainCount）。后台看不到谁订阅了、还剩几次，
    /// 出问题时（比如"我明明订阅了却没收到通知"）没法排查。
    /// </summary>
    public class SubscriberView
    {
        public int Id { get; set; }

        public int UserId { get; set; }

        /// <summary>登录账号</summary>
        public string UserName { get; set; }

        /// <summary>真实姓名</summary>
        public string RealName { get; set; }

        /// <summary>手机号（小程序手机号登录时拿到）</summary>
        public string Phone { get; set; }

        /// <summary>微信 openid 原文，排查问题用</summary>
        public string OpenId { get; set; }

        /// <summary>脱敏后的 openid：前 6 位…后 4 位，列表默认显示这个</summary>
        public string MaskedOpenId
        {
            get
            {
                if (string.IsNullOrEmpty(OpenId) || OpenId.Length <= 12) return OpenId;

                return OpenId.Substring(0, 6) + "…" + OpenId.Substring(OpenId.Length - 4);
            }
        }

        /// <summary>订阅的消息模板 ID</summary>
        public string TemplateId { get; set; }

        /// <summary>
        /// 剩余可推送次数。微信的一次性订阅是"订阅一次只能推一条"，
        /// 0 表示额度用完了，用户要再点一次订阅才会有。
        /// </summary>
        public int RemainCount { get; set; }

        public DateTime UpdateTime { get; set; }

        /// <summary>展示名：优先真实姓名，没有就用账号</summary>
        public string DisplayName
        {
            get
            {
                if (!string.IsNullOrEmpty(RealName)) return RealName;
                return string.IsNullOrEmpty(UserName) ? ("用户#" + UserId) : UserName;
            }
        }
    }
}
