using System.Data;
using Microsoft.Data.SqlClient;

namespace Wsy.Api.Data;

/// <summary>
/// 数据库连接工厂。用 Dapper 直接写 SQL，不引 EF Core —— 采集接口是高频写入，
/// 手写 SQL 的 UPSERT 比 ORM 跟踪实体快得多，也不用维护第二套实体映射。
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
