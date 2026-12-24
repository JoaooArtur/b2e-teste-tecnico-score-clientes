using ClienteScore.Application;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;

namespace ClienteScore.IntegrationTests.Apoio;

public sealed class ApiFixture : IAsyncLifetime
{
    public static readonly DateOnly Hoje = new(2026, 6, 15);

    public static readonly string[] Migracoes =
    [
        "V001__criar_tabela_clientes", "V002__indice_para_listagem", "V003__ordenar_nomes_em_portugues",
        "V004__idempotencia_e_auditoria", "V005__indices_da_listagem",
    ];

    private readonly PostgreSqlContainer _banco = new PostgreSqlBuilder("postgres:17-alpine").Build();

    public ApiFactory Factory { get; private set; } = null!;

    public HttpClient Client { get; private set; } = null!;

    public string ConnectionString => _banco.GetConnectionString() + ";Max Auto Prepare=20";

    public async Task InitializeAsync()
    {
        await _banco.StartAsync();
        Factory = new ApiFactory(ConnectionString);
        Client = Factory.CreateClient();
    }

    public async Task<string> CriarBancoVazioAsync()
    {
        var nome = $"teste_{Guid.NewGuid():N}";
        await using var dataSource = NpgsqlDataSource.Create(ConnectionString);
        await using var comando = dataSource.CreateCommand($"CREATE DATABASE {nome}");
        await comando.ExecuteNonQueryAsync();

        return new NpgsqlConnectionStringBuilder(ConnectionString) { Database = nome }.ConnectionString;
    }

    public Task<List<string>> LerAsync(string sql) => LerAsync(ConnectionString, sql);

    public static async Task<List<string>> LerAsync(string banco, string sql)
    {
        await using var dataSource = NpgsqlDataSource.Create(banco);
        await using var comando = dataSource.CreateCommand(sql);
        await using var reader = await comando.ExecuteReaderAsync();
        var valores = new List<string>();
        while (await reader.ReadAsync())
            valores.Add(reader.GetString(0));

        return valores;
    }

    public static async Task ExecutarAsync(string banco, string sql)
    {
        await using var dataSource = NpgsqlDataSource.Create(banco);
        await using var comando = dataSource.CreateCommand(sql);
        await comando.ExecuteNonQueryAsync();
    }

    public async Task DisposeAsync()
    {
        Client.Dispose();
        await Factory.DisposeAsync();
        await _banco.DisposeAsync();
    }
}

public sealed class ApiFactory(string connectionString) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:ClienteScore", connectionString);
        builder.ConfigureTestServices(s => s.AddSingleton<IRelogio>(new RelogioFixo(ApiFixture.Hoje)));
    }
}

public sealed class RelogioFixo(DateOnly hoje) : IRelogio
{
    public DateOnly Hoje() => hoje;
}

[CollectionDefinition(Nome)]
public sealed class ApiCollection : ICollectionFixture<ApiFixture>
{
    public const string Nome = "api";
}
