using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace Wsy.Api.Services;

/// <summary>小程序登录态签发。</summary>
public class JwtHelper
{
    private readonly IConfiguration _config;

    public JwtHelper(IConfiguration config)
    {
        _config = config;
    }

    public string CreateToken(int userId, string userName, string realName)
    {
        string secret = _config["Jwt:Secret"] ?? "wsy-default-secret-please-change-it-32chars";
        int days = _config.GetValue<int?>("Jwt:ExpireDays") ?? 7;

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
            new Claim(ClaimTypes.Name, userName ?? ""),
            new Claim("realName", realName ?? "")
        };

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: _config["Jwt:Issuer"] ?? "Wsy.Api",
            audience: _config["Jwt:Audience"] ?? "Wsy.MiniProgram",
            claims: claims,
            expires: DateTime.Now.AddDays(days),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}

/// <summary>
/// 密码散列。算法必须和 Wsy.Web 的 SecurityHelper 完全一致，
/// 否则小程序用后台账号登录会一直提示密码错误。
///
/// 规则：SHA256(固定盐 + 明文 + 固定盐)，输出大写十六进制。
/// </summary>
public static class PasswordHasher
{
    private const string GlobalSalt = "Wsy@2026#EnvMon";

    public static string Hash(string plainText)
    {
        if (string.IsNullOrEmpty(plainText)) return string.Empty;

        using var sha = SHA256.Create();
        byte[] bytes = Encoding.UTF8.GetBytes(GlobalSalt + plainText + GlobalSalt);
        byte[] hash = sha.ComputeHash(bytes);

        var sb = new StringBuilder(hash.Length * 2);
        foreach (byte b in hash) sb.Append(b.ToString("X2"));
        return sb.ToString();
    }

    public static bool Verify(string plainText, string hashed)
    {
        if (string.IsNullOrEmpty(hashed)) return false;
        return string.Equals(Hash(plainText), hashed, StringComparison.OrdinalIgnoreCase);
    }
}
