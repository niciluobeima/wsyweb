using System;
using System.Data;
using MySql.Data.MySqlClient;
using Wsy.Job.Hosting;

namespace Wsy.Job.Data;

/// <summary>
/// 数据库连接工厂。
///
/// 说明：Wsy.Api 里也有一份同名同实现的类。两个进程互相独立部署，
/// 各自带一份比抽公共库更省事（这里总共就 20 行代码，复制成本远低于维护成本）。
///
/// net48 版不再注入 IConfiguration，改为直接读 appsettings.json（见 AppSettings）。
/// </summary>
public class DbConnectionFactory
{
    private readonly string _connectionString;

    public DbConnectionFactory()
    {
        _connectionString = AppSettings.GetConnectionString("WsyDb");

        if (string.IsNullOrWhiteSpace(_connectionString))
        {
            throw new InvalidOperationException(
                "appsettings.json 里没有配置 ConnectionStrings:WsyDb（" + AppSettings.FilePath + "）");
        }
    }

    public IDbConnection Create()
    {
        var connection = new MySqlConnection(_connectionString);
        connection.Open();
        return connection;
    }
}
