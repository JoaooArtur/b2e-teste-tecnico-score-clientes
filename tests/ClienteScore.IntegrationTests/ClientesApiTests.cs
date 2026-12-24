using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ClienteScore.Application.Clientes;
using ClienteScore.Domain.Clientes;
using ClienteScore.IntegrationTests.Apoio;
using Microsoft.AspNetCore.Mvc;
using Npgsql;

namespace ClienteScore.IntegrationTests;

[Collection(ApiCollection.Nome)]
public sealed class ClientesApiTests(ApiFixture fixture)
{
    private readonly HttpClient _client = fixture.Client;

    private static object Corpo(
        string? cpf,
        decimal rendaAnual = 85_000m,
        string dataNascimento = "1990-01-10",
        string nome = "Maria Silva") => new
        {
            cpf,
            nome,
            email = "maria@exemplo.com",
            dataNascimento,
            telefone = new { ddd = "11", numero = "987654321" },
            endereco = new { logradouro = "Av. Paulista", numero = "1000", complemento = "Apto 12", cep = "01310-100", uf = "SP" },
            rendaAnual,
        };

    private static object CorpoAtualizacao(decimal rendaAnual, string dataNascimento) => new
    {
        nome = "Maria Souza",
        email = "maria.souza@exemplo.com",
        dataNascimento,
        telefone = new { ddd = "21", numero = "33334444" },
        endereco = new { logradouro = "Rua Nova", numero = "10", cep = "20000000", uf = "RJ" },
        rendaAnual,
    };

    private async Task<ClienteResponse> CadastrarAsync(string cpf, decimal renda = 85_000m, string nascimento = "1990-01-10", string nome = "Maria Silva")
    {
        var resposta = await _client.PostAsJsonAsync("/api/clientes", Corpo(cpf, renda, nascimento, nome));
        Assert.Equal(HttpStatusCode.Created, resposta.StatusCode);
        return (await resposta.Content.ReadFromJsonAsync<ClienteResponse>())!;
    }

    private static async Task<ProblemDetails> LerProblemaAsync(HttpResponseMessage resposta, HttpStatusCode esperado)
    {
        Assert.Equal(esperado, resposta.StatusCode);
        Assert.Equal("application/problem+json", resposta.Content.Headers.ContentType?.MediaType);
        return (await resposta.Content.ReadFromJsonAsync<ProblemDetails>())!;
    }

    [Fact]
    public async Task Post_cadastra_e_devolve_201_com_location_e_score()
    {
        var cpf = GeradorDeCpf.Novo();

        var resposta = await _client.PostAsJsonAsync("/api/clientes", Corpo(GeradorDeCpf.ComMascara(cpf), rendaAnual: 150_000m, dataNascimento: "1980-05-01"));

        Assert.Equal(HttpStatusCode.Created, resposta.StatusCode);
        Assert.Equal($"/api/clientes/{cpf}", resposta.Headers.Location?.OriginalString);

        var cliente = (await resposta.Content.ReadFromJsonAsync<ClienteResponse>())!;
        Assert.Equal(cpf, cliente.Cpf);
        Assert.Equal("01310100", cliente.Endereco.Cep);
        Assert.Equal(500, cliente.Score.Valor);
        Assert.Equal("BOM", cliente.Score.Classificacao);
        Assert.Equal([new("rendaAnual", 300), new("idade", 200)], cliente.Score.Composicao);
    }

    [Theory]
    [InlineData("59999.99", "2001-06-16", 150, "MAU")]      // 24 anos: faz 25 amanhã
    [InlineData("60000", "2001-06-15", 350, "REGULAR")]     // 25 anos hoje
    [InlineData("120000", "1985-06-16", 350, "REGULAR")]    // 40 anos: faz 41 amanhã
    [InlineData("120000.01", "1985-06-15", 500, "BOM")]     // 41 anos hoje
    [InlineData("59999.99", "2001-06-15", 250, "REGULAR")]  // nota de corte de REGULAR
    [InlineData("120000", "1985-06-15", 400, "BOM")]        // nota de corte de BOM
    public async Task Score_nos_limites_das_faixas_e_igual_ao_gravar_e_ao_ler(string renda, string nascimento, int valor, string classificacao)
    {
        var cpf = GeradorDeCpf.Novo();

        var cadastrado = await CadastrarAsync(cpf, decimal.Parse(renda, CultureInfo.InvariantCulture), nascimento);
        var lido = (await _client.GetFromJsonAsync<ClienteResponse>($"/api/clientes/{cpf}"))!;

        Assert.All([cadastrado, lido], c => Assert.Equal((valor, classificacao), (c.Score.Valor, c.Score.Classificacao)));
    }

    [Fact]
    public async Task Valores_no_limite_e_caracteres_especiais_sao_gravados_sem_perda()
    {
        const string sql = "D'Ávila \"Zé\" 😀 '); DROP TABLE clientes; --";
        var corpo = new CadastrarClienteRequest(
            GeradorDeCpf.Novo(),
            sql.PadRight(150, 'ã'),
            "a@" + string.Join('.', new string('b', 60), new string('c', 60), new string('d', 60), new string('e', 60)) + ".com.br",
            new DateOnly(1896, 6, 15),
            new TelefoneDto("99", "999999999"),
            new EnderecoDto(new string('ç', 200), new string('1', 20), new string('é', 100), "99999999", "TO"),
            9_999_999_999_999.99m);

        (await _client.PostAsJsonAsync("/api/clientes", corpo)).EnsureSuccessStatusCode();
        var lido = (await _client.GetFromJsonAsync<ClienteResponse>($"/api/clientes/{corpo.Cpf}"))!;

        Assert.Equal(
            (corpo.Nome, corpo.Email, corpo.DataNascimento, corpo.Telefone, corpo.Endereco, corpo.RendaAnual),
            (lido.Nome, lido.Email, lido.DataNascimento, lido.Telefone, lido.Endereco, lido.RendaAnual));
    }

    [Fact]
    public async Task Put_muda_a_data_de_atualizacao_e_mantem_a_de_criacao()
    {
        var cpf = GeradorDeCpf.Novo();
        await CadastrarAsync(cpf);
        var antes = await LerDatasAsync(cpf);

        (await _client.PutAsJsonAsync($"/api/clientes/{cpf}", CorpoAtualizacao(1_000m, "1990-01-01"))).EnsureSuccessStatusCode();
        var depois = await LerDatasAsync(cpf);

        Assert.Equal(antes.CriadoEm, antes.AtualizadoEm);
        Assert.Equal(antes.CriadoEm, depois.CriadoEm);
        Assert.True(depois.AtualizadoEm > antes.AtualizadoEm);
    }

    private async Task<(DateTime CriadoEm, DateTime AtualizadoEm)> LerDatasAsync(string cpf)
    {
        await using var dataSource = NpgsqlDataSource.Create(fixture.ConnectionString);
        await using var comando = dataSource.CreateCommand($"SELECT criado_em, atualizado_em FROM clientes WHERE cpf = '{cpf}'");
        await using var reader = await comando.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        return (reader.GetDateTime(0), reader.GetDateTime(1));
    }

    [Fact]
    public async Task Json_de_resposta_segue_o_contrato_documentado()
    {
        var cpf = GeradorDeCpf.Novo();
        await CadastrarAsync(cpf, renda: 60_000m, nascimento: "2001-06-15");

        var json = JsonNode.Parse(await _client.GetStringAsync($"/api/clientes/{cpf}"))!;

        Assert.Equal("2001-06-15", json["dataNascimento"]!.GetValue<string>());
        Assert.Equal("60000.00", json["rendaAnual"]!.ToJsonString());
        Assert.Equal(350, json["score"]!["valor"]!.GetValue<int>());
        Assert.Equal("REGULAR", json["score"]!["classificacao"]!.GetValue<string>());
        Assert.Equal("Apto 12", json["endereco"]!["complemento"]!.GetValue<string>());
    }

    [Fact]
    public async Task Post_com_cpf_ja_cadastrado_devolve_409()
    {
        var cpf = GeradorDeCpf.Novo();
        await CadastrarAsync(cpf);

        var resposta = await _client.PostAsJsonAsync("/api/clientes", Corpo(GeradorDeCpf.ComMascara(cpf)));

        var problema = await LerProblemaAsync(resposta, HttpStatusCode.Conflict);
        Assert.Contains(cpf, problema.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Posts_simultaneos_com_o_mesmo_cpf_cadastram_um_so()
    {
        var cpf = GeradorDeCpf.Novo();

        var respostas = await Task.WhenAll(Enumerable.Range(0, 10)
            .Select(_ => _client.PostAsJsonAsync("/api/clientes", Corpo(cpf))));

        Assert.Single(respostas, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(9, respostas.Count(r => r.StatusCode == HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Post_invalido_devolve_400_com_todos_os_erros_por_campo()
    {
        var corpo = new
        {
            cpf = "123.456.789-00",
            nome = "",
            email = "nao-e-email",
            dataNascimento = "2026-06-16",
            telefone = new { ddd = "1", numero = "12" },
            endereco = new { logradouro = "Rua", numero = "1", cep = "123", uf = "SPX" },
            rendaAnual = -0.01m,
        };

        var resposta = await _client.PostAsJsonAsync("/api/clientes", corpo);

        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
        var problema = (await resposta.Content.ReadFromJsonAsync<ValidationProblemDetails>())!;
        Assert.Equal(
            ["cpf", "dataNascimento", "email", "endereco.cep", "endereco.uf", "nome", "rendaAnual", "telefone.ddd", "telefone.numero"],
            problema.Errors.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(["A data de nascimento não pode estar no futuro."], problema.Errors["dataNascimento"]);
        Assert.Equal(["A renda anual não pode ser negativa."], problema.Errors["rendaAnual"]);
    }

    [Fact]
    public async Task Post_com_campos_ausentes_devolve_400_com_campos_obrigatorios()
    {
        var resposta = await _client.PostAsJsonAsync("/api/clientes", new { });

        var problema = (await resposta.Content.ReadFromJsonAsync<ValidationProblemDetails>())!;
        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
        Assert.Equal(
            ["cpf", "dataNascimento", "email", "endereco", "nome", "rendaAnual", "telefone"],
            problema.Errors.Keys.Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("{ isto não é json", null)]
    [InlineData("""{ "rendaAnual": "85000" }""", "rendaAnual")]
    [InlineData("""{ "dataNascimento": "10/01/1990" }""", "dataNascimento")]
    [InlineData("""{ "campoQueNaoExiste": 1 }""", "campoQueNaoExiste")]
    public async Task Post_com_json_invalido_devolve_400(string json, string? campo)
    {
        var resposta = await _client.PostAsync("/api/clientes", new StringContent(json, Encoding.UTF8, "application/json"));

        var problema = await LerProblemaAsync(resposta, HttpStatusCode.BadRequest);
        Assert.Equal("Corpo da requisição inválido.", problema.Title);
        if (campo is not null)
            Assert.Contains($"'{campo}'", problema.Detail, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    public async Task Post_sem_corpo_devolve_400(string corpo)
    {
        var resposta = await _client.PostAsync("/api/clientes", new StringContent(corpo, Encoding.UTF8, "application/json"));

        var problema = await LerProblemaAsync(resposta, HttpStatusCode.BadRequest);
        Assert.Equal("Um parâmetro ou o corpo da requisição está ausente ou não pôde ser lido.", problema.Detail);
    }

    [Fact]
    public async Task Get_por_cpf_aceita_mascara_e_devolve_score()
    {
        var cpf = GeradorDeCpf.Novo();
        await CadastrarAsync(cpf, renda: 30_000m, nascimento: "2005-01-01");

        var cliente = await _client.GetFromJsonAsync<ClienteResponse>($"/api/clientes/{GeradorDeCpf.ComMascara(cpf)}");

        Assert.Equal(cpf, cliente!.Cpf);
        Assert.Equal(150, cliente.Score.Valor);
        Assert.Equal("MAU", cliente.Score.Classificacao);
    }

    [Fact]
    public async Task Get_de_cpf_inexistente_devolve_404()
    {
        var resposta = await _client.GetAsync($"/api/clientes/{GeradorDeCpf.Novo()}");

        var problema = await LerProblemaAsync(resposta, HttpStatusCode.NotFound);
        Assert.Equal("Cliente não encontrado.", problema.Title);
    }

    [Fact]
    public async Task Get_de_cpf_invalido_devolve_400()
    {
        var resposta = await _client.GetAsync("/api/clientes/12345678900");

        await LerProblemaAsync(resposta, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Post_com_caractere_nulo_no_nome_devolve_400()
    {
        var resposta = await _client.PostAsJsonAsync("/api/clientes", Corpo(GeradorDeCpf.Novo(), nome: "Ma\0ria"));

        await LerProblemaAsync(resposta, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Post_que_nao_e_json_devolve_415()
    {
        using var corpo = new StringContent("{}", Encoding.UTF8, "text/plain");

        await LerProblemaAsync(await _client.PostAsync("/api/clientes", corpo), HttpStatusCode.UnsupportedMediaType);
    }

    [Fact]
    public async Task Put_substitui_os_dados_recalcula_e_persiste_o_score()
    {
        var cpf = GeradorDeCpf.Novo();
        await CadastrarAsync(cpf, renda: 150_000m, nascimento: "1980-01-01");

        var resposta = await _client.PutAsJsonAsync($"/api/clientes/{GeradorDeCpf.ComMascara(cpf)}", CorpoAtualizacao(30_000m, "2004-01-01"));

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        var atualizado = (await resposta.Content.ReadFromJsonAsync<ClienteResponse>())!;
        Assert.Equal(cpf, atualizado.Cpf);
        Assert.Equal(150, atualizado.Score.Valor);
        Assert.Equal("MAU", atualizado.Score.Classificacao);

        var lido = (await _client.GetFromJsonAsync<ClienteResponse>($"/api/clientes/{cpf}"))!;
        Assert.Equal("Maria Souza", lido.Nome);
        Assert.Equal("maria.souza@exemplo.com", lido.Email);
        Assert.Equal(new TelefoneDto("21", "33334444"), lido.Telefone);
        Assert.Equal(new EnderecoDto("Rua Nova", "10", null, "20000000", "RJ"), lido.Endereco);
        Assert.Equal(30_000m, lido.RendaAnual);
        Assert.Equal(150, lido.Score.Valor);
    }

    [Fact]
    public async Task Put_de_cpf_inexistente_devolve_404()
    {
        var resposta = await _client.PutAsJsonAsync($"/api/clientes/{GeradorDeCpf.Novo()}", CorpoAtualizacao(1_000m, "1990-01-01"));

        await LerProblemaAsync(resposta, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Put_com_dados_invalidos_devolve_400_mesmo_se_o_cpf_nao_existe()
    {
        var resposta = await _client.PutAsJsonAsync($"/api/clientes/{GeradorDeCpf.Novo()}", CorpoAtualizacao(-1m, "1990-01-01"));

        await LerProblemaAsync(resposta, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Put_invalido_devolve_400_e_nao_altera_o_cliente()
    {
        var cpf = GeradorDeCpf.Novo();
        await CadastrarAsync(cpf, renda: 85_000m);

        var resposta = await _client.PutAsJsonAsync($"/api/clientes/{cpf}", CorpoAtualizacao(-1m, "1990-01-01"));

        await LerProblemaAsync(resposta, HttpStatusCode.BadRequest);
        Assert.Equal(85_000m, (await _client.GetFromJsonAsync<ClienteResponse>($"/api/clientes/{cpf}"))!.RendaAnual);
    }

    [Fact]
    public async Task Put_nao_permite_trocar_o_cpf_pelo_corpo()
    {
        var cpf = GeradorDeCpf.Novo();
        await CadastrarAsync(cpf);

        var corpo = JsonSerializer.SerializeToNode(CorpoAtualizacao(1_000m, "1990-01-01"))!.AsObject();
        corpo["cpf"] = GeradorDeCpf.Novo();
        var resposta = await _client.PutAsJsonAsync($"/api/clientes/{cpf}", corpo);

        var problema = await LerProblemaAsync(resposta, HttpStatusCode.BadRequest);
        Assert.Contains("'cpf'", problema.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Erros_trazem_trace_id_para_correlacao_com_logs()
    {
        var resposta = await _client.GetAsync($"/api/clientes/{GeradorDeCpf.Novo()}");

        var problema = await LerProblemaAsync(resposta, HttpStatusCode.NotFound);
        Assert.True(problema.Extensions.ContainsKey("traceId"));
    }
}
