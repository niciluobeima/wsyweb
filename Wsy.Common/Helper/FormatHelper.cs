using System;
using System.Globalization;
using System.Text;

namespace Wsy.Common.Helper
{
    /// <summary>时间与数值格式化、展示用的工具。</summary>
    public static class FormatHelper
    {
        /// <summary>按小数位数格式化监测值，null 显示为 "--"。</summary>
        public static string FormatValue(decimal? value, int digits)
        {
            if (!value.HasValue) return "--";
            if (digits < 0) digits = 0;
            if (digits > 4) digits = 4;
            return value.Value.ToString("F" + digits, CultureInfo.InvariantCulture);
        }

        /// <summary>把值格式化成带单位的展示串。</summary>
        public static string FormatValueWithUnit(decimal? value, int digits, string unit)
        {
            string text = FormatValue(value, digits);
            if (text == "--" || string.IsNullOrEmpty(unit)) return text;
            return text + " " + unit;
        }

        /// <summary>友好时间：刚刚 / x 分钟前 / x 小时前 / 具体时间。</summary>
        public static string FriendlyTime(DateTime? time)
        {
            if (!time.HasValue) return "--";

            var span = DateTime.Now - time.Value;
            if (span.TotalSeconds < 0) return time.Value.ToString("yyyy-MM-dd HH:mm:ss");
            if (span.TotalSeconds < 60) return "刚刚";
            if (span.TotalMinutes < 60) return (int)span.TotalMinutes + " 分钟前";
            if (span.TotalHours < 24) return (int)span.TotalHours + " 小时前";
            if (span.TotalDays < 7) return (int)span.TotalDays + " 天前";
            return time.Value.ToString("yyyy-MM-dd HH:mm");
        }

        /// <summary>文件大小友好显示。</summary>
        public static string FriendlySize(long bytes)
        {
            string[] units = { "B", "KB", "MB", "GB" };
            double size = bytes;
            int index = 0;
            while (size >= 1024 && index < units.Length - 1)
            {
                size /= 1024;
                index++;
            }
            return size.ToString("F1") + " " + units[index];
        }

        /// <summary>截断过长文本，保留头部并加省略号。</summary>
        public static string Truncate(string text, int maxLength)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            if (text.Length <= maxLength) return text;
            return text.Substring(0, maxLength) + "…";
        }

        /// <summary>安全转 int，失败返回默认值。</summary>
        public static int ToInt(object value, int defaultValue = 0)
        {
            if (value == null) return defaultValue;
            int result;
            return int.TryParse(Convert.ToString(value), out result) ? result : defaultValue;
        }

        /// <summary>安全转 decimal?，空串或非法返回 null。</summary>
        public static decimal? ToDecimalOrNull(object value)
        {
            if (value == null) return null;
            string text = Convert.ToString(value);
            if (string.IsNullOrWhiteSpace(text)) return null;
            decimal result;
            return decimal.TryParse(text, out result) ? result : (decimal?)null;
        }
    }
}
