using System;
using System.Security.Cryptography;
using System.Text;

namespace Wsy.Common.Helper
{
    /// <summary>
    /// 密码与签名工具。密码不存明文，统一用「盐 + SHA256」两次散列。
    /// </summary>
    public static class SecurityHelper
    {
        /// <summary>全局固定盐，改这里会让所有老密码失效。</summary>
        private const string GlobalSalt = "Wsy@2026#EnvMon";

        /// <summary>把明文密码散列成 64 位大写十六进制。</summary>
        public static string HashPassword(string plainText)
        {
            if (string.IsNullOrEmpty(plainText)) return string.Empty;

            using (var sha = SHA256.Create())
            {
                byte[] bytes = Encoding.UTF8.GetBytes(GlobalSalt + plainText + GlobalSalt);
                byte[] hash = sha.ComputeHash(bytes);
                var sb = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) sb.Append(b.ToString("X2"));
                return sb.ToString();
            }
        }

        /// <summary>校验明文密码是否与库里的散列一致（忽略大小写）。</summary>
        public static bool VerifyPassword(string plainText, string hashed)
        {
            if (string.IsNullOrEmpty(hashed)) return false;
            return string.Equals(HashPassword(plainText), hashed, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>生成指定长度的随机串，用于盐、Token、文件名后缀。</summary>
        public static string RandomString(int length)
        {
            const string chars = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
            var buffer = new byte[length];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(buffer);
            }

            var sb = new StringBuilder(length);
            foreach (byte b in buffer)
            {
                sb.Append(chars[b % chars.Length]);
            }
            return sb.ToString();
        }

        /// <summary>计算登录票据签名：userId|过期时间|密钥 的 MD5。</summary>
        public static string SignTicket(int userId, long expireTicks, string secret)
        {
            string raw = userId + "|" + expireTicks + "|" + secret;
            using (var md5 = MD5.Create())
            {
                byte[] hash = md5.ComputeHash(Encoding.UTF8.GetBytes(raw));
                var sb = new StringBuilder(32);
                foreach (byte b in hash) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }
    }
}
