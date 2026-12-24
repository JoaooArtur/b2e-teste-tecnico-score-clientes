using System.Globalization;
using ClienteScore.Infrastructure.Persistencia;
using ClienteScore.IntegrationTests.Apoio;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace ClienteScore.IntegrationTests;

[Collection(ApiCollection.Nome)]
public sealed class BancoTests(ApiFixture fixture)
{
    [Fact]
    public async Task Replicas_subindo_juntas_aplicam_cada_migracao_uma_vez()
    {
        var banco = await fixture.CriarBancoVazioAsync();

        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => MigrarAsync(banco)));

        Assert.Equal(ApiFixture.Migracoes, await ApiFixture.LerAsync(banco, "SELECT versao FROM schema_migrations ORDER BY versao"));
    }

    [Fact]
    public async Task Migracao_de_um_banco_com_dados_preserva_os_clientes()
    {
        var banco = await fixture.CriarBancoVazioAsync();
        await ApiFixture.ExecutarAsync(banco, "CREATE TABLE schema_migrations (versao text PRIMARY KEY, aplicada_em timestamptz NOT NULL DEFAULT now())");
        foreach (var (versao, sql) in MigradorDeBanco.CarregarScripts().Take(3))
            await ApiFixture.ExecutarAsync(banco, $"{sql}; INSERT INTO schema_migrations (versao) VALUES ('{versao}')");
        await ApiFixture.ExecutarAsync(banco, Insert("52998224725", nome: "Zeca", renda: 150_000.10m));
        await ApiFixture.ExecutarAsync(banco, Insert("11144477735", nome: "Álvaro", renda: 1_000m));

        await using var factory = new ApiFactory(banco);
        var clientes = await factory.CreateClient().ListarTodosAsync("/api/clientes");

        Assert.Equal([("Álvaro", "11144477735", 1_000m), ("Zeca", "52998224725", 150_000.10m)], clientes.Select(c => (c.Nome, c.Cpf, c.RendaAnual)));
        Assert.All(clientes, c => Assert.Equal(new DateOnly(1990, 1, 1), c.DataNascimento));
    }

    [Fact]
    public async Task Migracao_ao_iniciar_pode_ser_desligada()
    {
        var banco = await fixture.CriarBancoVazioAsync();
        await using var factory = new ApiFactory(banco).WithWebHostBuilder(b => b.UseSetting("Banco:MigrarAoIniciar", "false"));

        (await factory.CreateClient().GetAsync("/health")).EnsureSuccessStatusCode();

        Assert.Empty(await ApiFixture.LerAsync(banco, "SELECT tablename::text FROM pg_tables WHERE schemaname = 'public'"));
    }

    [Theory]
    [InlineData("5299822472x", "SP", "01310100", 0, "ck_clientes_cpf_digitos")]
    [InlineData("52998224725", "sp", "01310100", 0, "ck_clientes_uf")]
    [InlineData("52998224725", "SP", "0131010x", 0, "ck_clientes_cep")]
    [InlineData("52998224725", "SP", "01310100", -1, "ck_clientes_renda_nao_negativa")]
    public async Task Constraints_rejeitam_dados_invalidos(string cpf, string uf, string cep, int renda, string constraint)
    {
        var ex = await Assert.ThrowsAsync<PostgresException>(() => ApiFixture.ExecutarAsync(fixture.ConnectionString, Insert(cpf, uf: uf, cep: cep, renda: renda)));

        Assert.Equal(constraint, ex.ConstraintName);
    }

    [Fact]
    public async Task Constraint_garante_cpf_unico()
    {
        var insert = Insert(GeradorDeCpf.Novo());
        await ApiFixture.ExecutarAsync(fixture.ConnectionString, insert);

        var ex = await Assert.ThrowsAsync<PostgresException>(() => ApiFixture.ExecutarAsync(fixture.ConnectionString, insert));

        Assert.Equal("uq_clientes_cpf", ex.ConstraintName);
    }

    private static string Insert(string cpf, string nome = "Ana", string uf = "SP", string cep = "01310100", decimal renda = 0) => string.Create(CultureInfo.InvariantCulture, $"""
        INSERT INTO clientes (cpf, nome, email, data_nascimento, telefone_ddd, telefone_numero,
                              endereco_logradouro, endereco_numero, endereco_cep, endereco_uf, renda_anual)
        VALUES ('{cpf}', '{nome}', 'ana@exemplo.com', '1990-01-01', '11', '12345678', 'Rua A', '1', '{cep}', '{uf}', {renda})
        """);

    private static async Task MigrarAsync(string banco)
    {
        await using var dataSource = NpgsqlDataSource.Create(banco);
        await new MigradorDeBanco(dataSource, NullLogger<MigradorDeBanco>.Instance).MigrarAsync();
    }
}
