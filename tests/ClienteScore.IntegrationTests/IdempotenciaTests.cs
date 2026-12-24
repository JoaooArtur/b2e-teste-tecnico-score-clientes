using System.Net;
using System.Net.Http.Json;
using ClienteScore.Application.Clientes;
using ClienteScore.IntegrationTests.Apoio;
using Microsoft.AspNetCore.Mvc;

namespace ClienteScore.IntegrationTests;

[Collection(ApiCollection.Nome)]
public sealed class IdempotenciaTests(ApiFixture fixture)
{
    private readonly string _chave = Guid.NewGuid().ToString();
    private readonly string _cpf = GeradorDeCpf.Novo();

    [Fact]
    public async Task Repetir_com_a_mesma_chave_devolve_a_mesma_resposta()
    {
        var primeira = await EnviarAsync(_chave, _cpf);
        var segunda = await EnviarAsync(_chave, GeradorDeCpf.ComMascara(_cpf));

        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Created], [primeira.StatusCode, segunda.StatusCode]);
        Assert.Equal(await primeira.Content.ReadAsStringAsync(), await segunda.Content.ReadAsStringAsync());
        Assert.Equal(primeira.Headers.Location, segunda.Headers.Location);
        Assert.False(primeira.Headers.Contains("Idempotency-Replayed"));
        Assert.Equal(["true"], segunda.Headers.GetValues("Idempotency-Replayed"));
    }

    [Fact]
    public async Task Requisicoes_simultaneas_com_a_mesma_chave_cadastram_uma_vez_e_todas_dao_certo()
    {
        var respostas = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => EnviarAsync(_chave, _cpf)));

        Assert.All(respostas, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        Assert.Single(respostas, r => !r.Headers.Contains("Idempotency-Replayed"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Mesma_chave_com_outros_dados_devolve_422_e_nao_cadastra(bool mesmoCpf)
    {
        await EnviarAsync(_chave, _cpf);
        var cpf = mesmoCpf ? _cpf : GeradorDeCpf.Novo();

        var resposta = await EnviarAsync(_chave, cpf, renda: 1m);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, resposta.StatusCode);
        Assert.Equal("Chave de idempotência reutilizada.", (await resposta.Content.ReadFromJsonAsync<ProblemDetails>())!.Title);
        if (!mesmoCpf)
            Assert.Equal(HttpStatusCode.NotFound, (await fixture.Client.GetAsync($"/api/clientes/{cpf}")).StatusCode);
    }

    [Fact]
    public async Task Chave_nova_nao_esconde_cpf_repetido()
    {
        await EnviarAsync(_chave, _cpf);

        Assert.Equal(HttpStatusCode.Conflict, (await EnviarAsync(Guid.NewGuid().ToString(), _cpf)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await EnviarAsync(null, _cpf)).StatusCode);
    }

    [Fact]
    public async Task Tentativa_invalida_nao_gasta_a_chave()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await EnviarAsync(_chave, _cpf, renda: -1m)).StatusCode);

        Assert.Equal(HttpStatusCode.Created, (await EnviarAsync(_chave, _cpf)).StatusCode);
    }

    [Fact]
    public async Task Chave_longa_demais_devolve_400()
    {
        var resposta = await EnviarAsync(new string('x', 256), _cpf);

        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
        Assert.Contains("Idempotency-Key", (await resposta.Content.ReadFromJsonAsync<ValidationProblemDetails>())!.Errors.Keys);
    }

    private async Task<HttpResponseMessage> EnviarAsync(string? chave, string cpf, decimal renda = 85_000m)
    {
        using var requisicao = new HttpRequestMessage(HttpMethod.Post, "/api/clientes")
        {
            Content = JsonContent.Create(new CadastrarClienteRequest(
                cpf, "Maria Silva", "maria@exemplo.com", new DateOnly(1990, 1, 10),
                new TelefoneDto("11", "987654321"), new EnderecoDto("Av. Paulista", "1000", null, "01310100", "SP"), renda)),
        };
        if (chave is not null)
            requisicao.Headers.Add("Idempotency-Key", chave);

        return await fixture.Client.SendAsync(requisicao);
    }
}
