using System.Data;
using Microsoft.Data.SqlClient;

namespace Wsy.Job.Data;

/// <summary>
/// 数据库连接工厂。
///
/// 说明：Wsy.Api 里也有一份同名同实现的类。两个进程互相独立部署，
/// 各自带一份比抽公共库更省事（抽库要处理 netstandard 兼容，
/// 而这里总共就 20 行代码，复制成本远低于维护成本）。
/// </summary>
public class DbConnectionFactory
{
    private readonly string _connectionString;

    public DbConnectionFactory(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("WsyDb");

        if (string.IsNullOrWhiteSpace(_connectionString))
        {
            throw new InvalidOperationException("appsettings.json 里没有配置 ConnectionStrings:WsyDb");
        }
    }

    public IDbConnection Create()
    {
        var connection = new SqlConnection(_connectionString);
        connection.Open();
        return connection;
    }
}
