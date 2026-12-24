using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http.Json;
using ClienteScore.Application.Clientes;
using ClienteScore.IntegrationTests.Apoio;
using Microsoft.AspNetCore.Mvc;

namespace ClienteScore.IntegrationTests;

// Cada teste usa um banco próprio, para o conteúdo da lista ser conhecido.
[Collection(ApiCollection.Nome)]
[SuppressMessage("Design", "CA1001", Justification = "O xUnit descarta por IAsyncLifetime.")]
public sealed class ListagemTests(ApiFixture fixture) : IAsyncLifetime
{
    private ApiFactory _factory = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        _factory = new ApiFactory(await fixture.CriarBancoVazioAsync());
        _client = _factory.CreateClient();
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    [Fact]
    public async Task Banco_vazio_devolve_lista_vazia_sem_link()
    {
        var resposta = await _client.GetAsync("/api/clientes");

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        Assert.Equal("[]", await resposta.Content.ReadAsStringAsync());
        Assert.False(resposta.Headers.Contains("Link"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("?uf=SP")]
    [InlineData("?classificacao=REGULAR")]
    public async Task Sem_pedir_paginacao_devolve_todos_sem_link(string query)
    {
        for (var i = 0; i < 101; i++)
            await CadastrarAsync("Cliente");

        var resposta = await _client.GetAsync($"/api/clientes{query}");

        Assert.Equal(101, (await resposta.Content.ReadFromJsonAsync<List<ClienteResponse>>())!.Select(c => c.Cpf).Distinct().Count());
        Assert.False(resposta.Headers.Contains("Link"));
    }

    [Fact]
    public async Task Ordena_como_em_portugues_ignorando_acentos_e_maiusculas()
    {
        foreach (var nome in new[] { "Zeca", "Érica", "Bruno", "ana maria", "Álvaro", "Bruno" })
            await CadastrarAsync(nome);

        var clientes = await _client.ListarTodosAsync("/api/clientes?tamanho=1");

        Assert.Equal(["Álvaro", "ana maria", "Bruno", "Bruno", "Érica", "Zeca"], clientes.Select(c => c.Nome));
    }

    [Theory]
    [InlineData("classificacao=BOM", "A B F")]
    [InlineData("classificacao=regular", "C")]
    [InlineData("classificacao=MAU", "D E")]
    [InlineData("uf=sp", "A C E")]
    [InlineData("uf=RJ&classificacao=MAU", "D")]
    [InlineData("uf=AC", "")]
    public async Task Filtra_por_classificacao_e_uf_mantendo_o_filtro_entre_paginas(string filtro, string esperados)
    {
        await CadastrarAsync("A", uf: "SP", renda: 150_000m);
        await CadastrarAsync("B", uf: "RJ", renda: 150_000m);
        await CadastrarAsync("C", uf: "SP", renda: 80_000m);
        await CadastrarAsync("D", uf: "RJ", renda: 10_000m, nascimento: "2005-01-01");
        await CadastrarAsync("E", uf: "SP", renda: 10_000m, nascimento: "2005-01-01");
        await CadastrarAsync("F", uf: "RJ", renda: 150_000m);

        var clientes = await _client.ListarTodosAsync($"/api/clientes?tamanho=1&{filtro}");

        Assert.Equal(esperados, string.Join(' ', clientes.Select(c => c.Nome)));
    }

    [Fact]
    public async Task Excluir_o_ultimo_cliente_da_pagina_nao_quebra_a_proxima()
    {
        await CadastrarAsync("A");
        var cpfDeB = await CadastrarAsync("B");
        await CadastrarAsync("C");

        var primeira = await _client.GetAsync("/api/clientes?tamanho=2");
        await _client.DeleteAsync($"/api/clientes/{cpfDeB}");
        var restante = await _client.ListarTodosAsync(primeira.ProximaPagina()!);

        Assert.Equal(["C"], restante.Select(c => c.Nome));
    }

    [Theory]
    [InlineData("tamanho=0", "tamanho")]
    [InlineData("tamanho=101", "tamanho")]
    [InlineData("depoisDe=52998224725", "depoisDe")]
    [InlineData("classificacao=OTIMO", "classificacao")]
    [InlineData("classificacao=2", "classificacao")]
    [InlineData("uf=XX", "uf")]
    public async Task Parametro_invalido_devolve_400(string query, string campo)
    {
        var resposta = await _client.GetAsync($"/api/clientes?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
        Assert.Equal([campo], (await resposta.Content.ReadFromJsonAsync<ValidationProblemDetails>())!.Errors.Keys);
    }

    [Fact]
    public async Task Tamanho_que_nao_e_numero_devolve_400()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync("/api/clientes?tamanho=abc")).StatusCode);
    }

    private async Task<string> CadastrarAsync(string nome, string uf = "SP", decimal renda = 85_000m, string nascimento = "1990-01-10")
    {
        var cpf = GeradorDeCpf.Novo();
        var resposta = await _client.PostAsJsonAsync("/api/clientes", new
        {
            cpf,
            nome,
            email = "x@exemplo.com",
            dataNascimento = nascimento,
            telefone = new { ddd = "11", numero = "987654321" },
            endereco = new { logradouro = "Rua A", numero = "1", cep = "01310100", uf },
            rendaAnual = renda,
        });
        resposta.EnsureSuccessStatusCode();
        return cpf;
    }
}
