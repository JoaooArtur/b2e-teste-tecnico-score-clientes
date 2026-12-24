using System.Net;
using System.Net.Http.Json;
using ClienteScore.Api.Logs;
using ClienteScore.Application.Clientes;
using ClienteScore.IntegrationTests.Apoio;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Options;

namespace ClienteScore.IntegrationTests;

[Collection(ApiCollection.Nome)]
public sealed class LgpdTests(ApiFixture fixture)
{
    private readonly HttpClient _client = fixture.Client;

    [Fact]
    public async Task Delete_apaga_o_cliente_e_so_deixa_a_trilha_sem_dados_pessoais()
    {
        var cpf = GeradorDeCpf.Novo();
        await CadastrarAsync(cpf, chave: Guid.NewGuid().ToString());
        var id = await IdDeAsync(cpf);

        var resposta = await _client.DeleteAsync($"/api/clientes/{GeradorDeCpf.ComMascara(cpf)}");

        Assert.Equal(HttpStatusCode.NoContent, resposta.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/api/clientes/{cpf}")).StatusCode);
        Assert.Empty(await fixture.LerAsync($"SELECT id::text FROM clientes WHERE id = {id}"));
        Assert.Empty(await fixture.LerAsync($"SELECT cliente_id::text FROM chaves_idempotencia WHERE cliente_id = {id}"));
        Assert.Equal(["CADASTRO", "EXCLUSAO"], await OperacoesAsync(id));
        Assert.All(
            await fixture.LerAsync($"SELECT a::text FROM auditoria_acessos a WHERE {id} = ANY (cliente_ids)"),
            linha => Assert.DoesNotMatch($"{cpf}|Maria|maria@", linha));
    }

    [Fact]
    public async Task Delete_de_cliente_inexistente_ou_ja_excluido_devolve_404_e_cpf_invalido_400()
    {
        var cpf = GeradorDeCpf.Novo();
        await CadastrarAsync(cpf);

        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"/api/clientes/{cpf}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.DeleteAsync($"/api/clientes/{cpf}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.DeleteAsync("/api/clientes/123")).StatusCode);
    }

    [Fact]
    public async Task Cpf_excluido_pode_ser_cadastrado_de_novo_ate_com_a_mesma_chave()
    {
        var cpf = GeradorDeCpf.Novo();
        await CadastrarAsync(cpf, chave: cpf);
        await _client.DeleteAsync($"/api/clientes/{cpf}");

        var resposta = await CadastrarAsync(cpf, chave: cpf);

        Assert.False(resposta.Headers.Contains("Idempotency-Replayed"));
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync($"/api/clientes/{cpf}")).StatusCode);
    }

    [Fact]
    public async Task Cada_acesso_fica_na_trilha_com_o_trace_id()
    {
        var cpf = GeradorDeCpf.Novo();
        await CadastrarAsync(cpf);
        var id = await IdDeAsync(cpf);
        var corpo = Dados(cpf);

        await _client.GetAsync($"/api/clientes/{cpf}");
        (await _client.PutAsJsonAsync($"/api/clientes/{cpf}", new { corpo.Nome, corpo.Email, corpo.DataNascimento, corpo.Telefone, corpo.Endereco, corpo.RendaAnual })).EnsureSuccessStatusCode();
        await ListarAteAsync(cpf);

        Assert.Equal(["CADASTRO", "CONSULTA", "ATUALIZACAO", "LISTAGEM"], await OperacoesAsync(id));
        Assert.Equal(["anonimo"], await fixture.LerAsync($"SELECT DISTINCT ator FROM auditoria_acessos WHERE {id} = ANY (cliente_ids) AND trace_id IS NOT NULL"));
        Assert.Empty(await fixture.LerAsync($"SELECT id::text FROM auditoria_acessos WHERE {id} = ANY (cliente_ids) AND trace_id IS NULL"));
    }

    [Fact]
    public async Task Sem_conseguir_auditar_o_acesso_nao_acontece()
    {
        var banco = await fixture.CriarBancoVazioAsync();
        await using var factory = new ApiFactory(banco);
        var client = factory.CreateClient();
        var cpf = GeradorDeCpf.Novo();
        (await client.PostAsJsonAsync("/api/clientes", Dados(cpf))).EnsureSuccessStatusCode();
        await ApiFixture.ExecutarAsync(banco, "DROP TABLE auditoria_acessos");

        Assert.Equal(HttpStatusCode.InternalServerError, (await client.GetAsync($"/api/clientes/{cpf}")).StatusCode);
        Assert.Equal(HttpStatusCode.InternalServerError, (await client.GetAsync("/api/clientes")).StatusCode);
        Assert.Equal(HttpStatusCode.InternalServerError, (await client.DeleteAsync($"/api/clientes/{cpf}")).StatusCode);
        Assert.Equal(["1"], await ApiFixture.LerAsync(banco, "SELECT count(*)::text FROM clientes"));
    }

    [Fact]
    public void Console_mascarado_e_a_unica_saida_de_log()
    {
        var provedor = Assert.Single(fixture.Factory.Services.GetServices<ILoggerProvider>());

        Assert.IsType<ConsoleLoggerProvider>(provedor);
        Assert.Equal(FormatadorDeLogMascarado.NomeDoFormatador, fixture.Factory.Services.GetRequiredService<IOptions<ConsoleLoggerOptions>>().Value.FormatterName);
        Assert.Contains(fixture.Factory.Services.GetServices<ConsoleFormatter>(), f => f is FormatadorDeLogMascarado);
    }

    private static CadastrarClienteRequest Dados(string cpf) => new(
        cpf, "Maria Silva", "maria@exemplo.com", new DateOnly(1990, 1, 10),
        new TelefoneDto("11", "987654321"), new EnderecoDto("Av. Paulista", "1000", null, "01310100", "SP"), 85_123.45m);

    private async Task<HttpResponseMessage> CadastrarAsync(string cpf, string? chave = null)
    {
        using var requisicao = new HttpRequestMessage(HttpMethod.Post, "/api/clientes") { Content = JsonContent.Create(Dados(cpf)) };
        if (chave is not null)
            requisicao.Headers.Add("Idempotency-Key", chave);

        var resposta = await _client.SendAsync(requisicao);
        Assert.Equal(HttpStatusCode.Created, resposta.StatusCode);
        return resposta;
    }

    private async Task<long> IdDeAsync(string cpf) =>
        long.Parse(Assert.Single(await fixture.LerAsync($"SELECT id::text FROM clientes WHERE cpf = '{cpf}'")), System.Globalization.CultureInfo.InvariantCulture);

    private Task<List<string>> OperacoesAsync(long id) =>
        fixture.LerAsync($"SELECT operacao FROM auditoria_acessos WHERE {id} = ANY (cliente_ids) ORDER BY id");

    private async Task ListarAteAsync(string cpf) =>
        Assert.Contains(await _client.ListarTodosAsync("/api/clientes?tamanho=100"), c => c.Cpf == cpf);
}
