using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ClienteScore.Api.Erros;
using ClienteScore.Application;
using ClienteScore.Domain.Clientes;
using ClienteScore.Domain.Comum;
using ClienteScore.Infrastructure;
using ClienteScore.Infrastructure.Persistencia;
using ClienteScore.IntegrationTests.Apoio;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ClienteScore.IntegrationTests;

[Collection(ApiCollection.Nome)]
public sealed class InfraestruturaTests(ApiFixture fixture)
{
    [Fact]
    public async Task Health_check_fica_saudavel_com_o_banco_no_ar()
    {
        var resposta = await fixture.Client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        Assert.Equal("Healthy", await resposta.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Health_check_fica_indisponivel_sem_banco()
    {
        await using var factory = new ApiFactory("Host=127.0.0.1;Port=1;Database=x;Username=x;Password=x;Timeout=1")
            .WithWebHostBuilder(b => b.UseSetting("Banco:MigrarAoIniciar", "false"));

        var resposta = await factory.CreateClient().GetAsync("/health");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, resposta.StatusCode);
    }

    [Fact]
    public async Task Documento_openapi_e_interface_swagger_estao_publicados()
    {
        var openapi = await fixture.Client.GetStringAsync("/openapi/v1.json");
        Assert.Contains("/api/clientes/{cpf}", openapi, StringComparison.Ordinal);
        Assert.Contains("\"title\": \"API de Score de Clientes\"", openapi, StringComparison.Ordinal);

        var swagger = await fixture.Client.GetAsync("/swagger/index.html");
        Assert.Equal(HttpStatusCode.OK, swagger.StatusCode);
    }

    [Theory]
    [InlineData("/api/clientes", "post", "201 400 409 415 422 500")]
    [InlineData("/api/clientes", "get", "200 400 500")]
    [InlineData("/api/clientes/{cpf}", "get", "200 400 404 500")]
    [InlineData("/api/clientes/{cpf}", "put", "200 400 404 415 500")]
    [InlineData("/api/clientes/{cpf}", "delete", "204 400 404 500")]
    public async Task Documento_openapi_lista_os_status_do_contrato(string rota, string metodo, string esperados)
    {
        var openapi = JsonNode.Parse(await fixture.Client.GetStringAsync("/openapi/v1.json"))!;

        var status = openapi["paths"]![rota]![metodo]!["responses"]!.AsObject().Select(r => r.Key).Order(StringComparer.Ordinal);

        Assert.Equal(esperados, string.Join(' ', status));
    }

    [Theory]
    [InlineData("GET", "/api/nao-existe", HttpStatusCode.NotFound)]
    [InlineData("PATCH", "/api/clientes/52998224725", HttpStatusCode.MethodNotAllowed)]
    public async Task Rota_ou_metodo_inexistente_tambem_devolve_problem_details(string metodo, string rota, HttpStatusCode esperado)
    {
        using var requisicao = new HttpRequestMessage(new HttpMethod(metodo), rota);

        var resposta = await fixture.Client.SendAsync(requisicao);

        Assert.Equal(esperado, resposta.StatusCode);
        Assert.Equal("application/problem+json", resposta.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Raiz_redireciona_para_a_documentacao()
    {
        using var client = fixture.Factory.CreateClient(new() { AllowAutoRedirect = false });

        var resposta = await client.GetAsync("/");

        Assert.Equal(HttpStatusCode.Redirect, resposta.StatusCode);
        Assert.Equal("/swagger", resposta.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Erro_inesperado_devolve_500_sem_vazar_detalhes_internos()
    {
        await using var factory = fixture.Factory.WithWebHostBuilder(b =>
            b.ConfigureTestServices(s => s.AddSingleton<IClienteRepository, RepositorioQueFalha>()));

        var resposta = await factory.CreateClient().GetAsync("/api/clientes");

        Assert.Equal(HttpStatusCode.InternalServerError, resposta.StatusCode);
        var corpo = await resposta.Content.ReadAsStringAsync();
        Assert.DoesNotContain("segredo", corpo, StringComparison.Ordinal);
        var problema = (await resposta.Content.ReadFromJsonAsync<ProblemDetails>())!;
        Assert.Equal("Erro interno.", problema.Title);
    }

    [Fact]
    public void Tratador_mapeia_excecao_desconhecida_para_500()
    {
        Assert.Equal(500, TratadorDeExcecoes.Traduzir(new InvalidOperationException()).Status);
    }

    [Fact]
    public void Erro_de_negocio_sem_traducao_para_http_e_erro_de_programacao()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ResultHttpExtensions.Traduzir(new ErroSemTraducao()));
    }

    private sealed record ErroSemTraducao() : Erro("x");

    [Fact]
    public async Task Migracoes_sao_idempotentes_e_registradas()
    {
        var migrador = fixture.Factory.Services.GetRequiredService<MigradorDeBanco>();

        await migrador.MigrarAsync();
        await migrador.MigrarAsync();

        Assert.Equal(ApiFixture.Migracoes, await fixture.LerAsync("SELECT versao FROM schema_migrations ORDER BY versao"));
    }

    [Fact]
    public async Task Repositorio_atualizar_cliente_inexistente_devolve_false()
    {
        var repositorio = fixture.Factory.Services.GetRequiredService<IClienteRepository>();
        var cliente = Cliente.Criar(GeradorDeCpf.Novo(), new DadosCliente("Ana", "ana@exemplo.com", new DateOnly(1990, 1, 1),
            new DadosTelefone("11", "12345678"), new DadosEndereco("Rua", "1", null, "01310100", "SP"), 1000m), ApiFixture.Hoje).Value;

        Assert.False(await repositorio.AtualizarAsync(cliente, default));
    }

    [Theory]
    [InlineData("2026-06-15T02:59:59Z", "2026-06-14")] // 23:59:59 em Brasília: ainda é dia 14
    [InlineData("2026-06-15T03:00:00Z", "2026-06-15")] // meia-noite em Brasília
    public void Relogio_de_negocio_usa_o_fuso_de_brasilia(string agoraUtc, string hojeEsperado)
    {
        var relogio = new RelogioDeNegocio(
            new TimeProviderFixo(DateTimeOffset.Parse(agoraUtc, System.Globalization.CultureInfo.InvariantCulture)),
            TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo"));

        Assert.Equal(DateOnly.Parse(hojeEsperado, System.Globalization.CultureInfo.InvariantCulture), relogio.Hoje());
    }

    [Theory]
    [InlineData(null, "2026-06-14")] // padrão: Brasília
    [InlineData("UTC", "2026-06-15")]
    public void Fuso_de_negocio_e_configuravel(string? fuso, string hojeEsperado)
    {
        var configuracao = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:ClienteScore"] = "Host=nao-usado",
                ["FusoHorarioDeNegocio"] = fuso,
            })
            .Build();
        using var provider = new ServiceCollection()
            .AddInfrastructure(configuracao)
            .AddSingleton<TimeProvider>(new TimeProviderFixo(new DateTimeOffset(2026, 6, 15, 2, 0, 0, TimeSpan.Zero)))
            .BuildServiceProvider();

        var hoje = provider.GetRequiredService<IRelogio>().Hoje();

        Assert.Equal(DateOnly.Parse(hojeEsperado, System.Globalization.CultureInfo.InvariantCulture), hoje);
    }

    [Fact]
    public void Sem_connection_string_a_aplicacao_falha_ao_subir_com_mensagem_clara()
    {
        var configuracao = new ConfigurationBuilder().Build();

        var ex = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddInfrastructure(configuracao));
        Assert.Contains("ClienteScore", ex.Message, StringComparison.Ordinal);
    }

    private sealed class TimeProviderFixo(DateTimeOffset agora) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => agora;
    }

    private sealed class RepositorioQueFalha : IClienteRepository
    {
        private static InvalidOperationException Falha() => new InvalidOperationException("segredo: senha do banco é 123");

        public Task<Cliente?> ObterPorCpfAsync(Cpf cpf, CancellationToken ct) => throw Falha();

        public Task<IReadOnlyList<ClienteRegistrado>> ListarPaginaAsync(ConsultaDeClientes consulta, CancellationToken ct) => throw Falha();

        public Task<bool> ExcluirAsync(Cpf cpf, CancellationToken ct) => throw Falha();

        public Task<Result<ResultadoDaInsercao>> InserirAsync(Cliente cliente, string? chaveDeIdempotencia, CancellationToken ct) => throw Falha();

        public Task<bool> AtualizarAsync(Cliente cliente, CancellationToken ct) => throw Falha();
    }
}
