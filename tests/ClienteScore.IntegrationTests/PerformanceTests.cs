using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ClienteScore.IntegrationTests.Apoio;
using Npgsql;

namespace ClienteScore.IntegrationTests;

[Collection(ApiCollection.Nome)]
public sealed class PerformanceTests(ApiFixture fixture)
{
    private const string Cpf = "52998224725";

    private static readonly object Corpo = new
    {
        nome = "Maria Silva",
        email = "maria@exemplo.com",
        dataNascimento = "1990-01-10",
        telefone = new { ddd = "11", numero = "987654321" },
        endereco = new { logradouro = "Av. Paulista", numero = "1000", cep = "01310100", uf = "SP" },
        rendaAnual = 85_000m,
    };

    [Fact]
    public async Task Busca_por_cpf_faz_um_comando_e_usa_o_indice_unico()
    {
        var sql = Assert.Single(await GravarAsync(() => fixture.Client.GetAsync($"/api/clientes/{Cpf}")));

        Assert.Contains("uq_clientes_cpf", await PlanoAsync(sql), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Atualizacao_faz_um_unico_comando_e_usa_o_indice_unico()
    {
        var sql = Assert.Single(await GravarAsync(() => fixture.Client.PutAsJsonAsync($"/api/clientes/{Cpf}", Corpo)));

        Assert.Contains("UPDATE clientes", sql, StringComparison.Ordinal);
        Assert.Contains("uq_clientes_cpf", await PlanoAsync(sql), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cadastro_faz_um_unico_comando()
    {
        var corpo = CorpoDeCadastro(GeradorDeCpf.Novo());

        var sql = Assert.Single(await GravarAsync(() => fixture.Client.PostAsJsonAsync("/api/clientes", corpo)));

        Assert.Contains("INSERT INTO clientes", sql, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Exclusao_faz_um_unico_comando_e_usa_o_indice_unico()
    {
        var sql = Assert.Single(await GravarAsync(() => fixture.Client.DeleteAsync($"/api/clientes/{Cpf}")));

        Assert.Contains("uq_clientes_cpf", await PlanoAsync(sql), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("", "ix_clientes_nome_id")]
    [InlineData("&uf=SP", "ix_clientes_uf_nome_id")]
    public async Task Paginas_usam_o_indice_de_listagem_sem_ordenar(string filtro, string indice)
    {
        for (var i = 0; i < 2; i++)
            (await fixture.Client.PostAsJsonAsync("/api/clientes", CorpoDeCadastro(GeradorDeCpf.Novo()))).EnsureSuccessStatusCode();

        HttpResponseMessage resposta = null!;
        var primeira = await GravarAsync(async () => resposta = await fixture.Client.GetAsync($"/api/clientes?tamanho=1{filtro}"));
        var seguinte = await GravarAsync(() => fixture.Client.GetAsync(resposta.ProximaPagina()));

        foreach (var comandos in new[] { primeira, seguinte })
        {
            Assert.Equal(2, comandos.Count);
            Assert.StartsWith("INSERT INTO auditoria_acessos", comandos[1], StringComparison.Ordinal);
            var plano = await PlanoAsync(comandos[0]);
            Assert.Contains(indice, plano, StringComparison.Ordinal);
            Assert.DoesNotContain("Sort", plano, StringComparison.Ordinal);
        }

        Assert.Contains("(ROW(", await PlanoAsync(seguinte[0]), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Lista_completa_le_o_banco_uma_vez_e_audita_em_um_comando()
    {
        (await fixture.Client.PostAsJsonAsync("/api/clientes", CorpoDeCadastro(GeradorDeCpf.Novo()))).EnsureSuccessStatusCode();

        var comandos = await GravarAsync(() => fixture.Client.GetAsync("/api/clientes"));

        Assert.Equal(2, comandos.Count);
        Assert.DoesNotContain("LIMIT", comandos[0], StringComparison.Ordinal);
        Assert.StartsWith("INSERT INTO auditoria_acessos", comandos[1], StringComparison.Ordinal);
    }

    private static JsonObject CorpoDeCadastro(string cpf)
    {
        var corpo = JsonSerializer.SerializeToNode(Corpo)!.AsObject();
        corpo["cpf"] = cpf;
        return corpo;
    }

    private static async Task<IReadOnlyList<string>> GravarAsync(Func<Task> acao)
    {
        using var gravador = new GravadorDeSql();
        await acao();
        return gravador.Comandos;
    }

    // Com poucas linhas o banco prefere outros planos; sem eles, dá para ver se o índice atende à consulta.
    private async Task<string> PlanoAsync(string sql)
    {
        await using var dataSource = NpgsqlDataSource.Create(fixture.ConnectionString);
        await using var conexao = await dataSource.OpenConnectionAsync();
        await using (var ajuste = new NpgsqlCommand("SET enable_seqscan = off; SET enable_bitmapscan = off", conexao))
            await ajuste.ExecuteNonQueryAsync();

        var comLiterais = Regex.Replace(sql, @"@(\w+)", parametro => parametro.Groups[1].Value switch
        {
            "cpf" => "'52998224725'",
            "id" => "1",
            "uf" => "'SP'",
            "nome" => "'Maria'",
            "limite" => "11",
            _ => "NULL",
        });
        await using var comando = new NpgsqlCommand($"EXPLAIN {comLiterais}", conexao);
        await using var reader = await comando.ExecuteReaderAsync();
        var linhas = new List<string>();
        while (await reader.ReadAsync())
            linhas.Add(reader.GetString(0));

        return string.Join('\n', linhas);
    }
}
