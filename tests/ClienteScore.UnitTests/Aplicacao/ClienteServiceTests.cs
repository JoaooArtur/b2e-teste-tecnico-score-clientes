using ClienteScore.Application;
using ClienteScore.Application.Clientes;
using ClienteScore.Domain.Clientes;
using ClienteScore.Domain.Comum;
using ClienteScore.Domain.Scoring;
using ClienteScore.UnitTests.Apoio;
using Microsoft.Extensions.DependencyInjection;

namespace ClienteScore.UnitTests.Aplicacao;

public sealed class ClienteServiceTests
{
    private readonly RepositorioEmMemoria _repositorio = new();
    private readonly AuditoriaEmMemoria _auditoria = new();
    private readonly RelogioFixo _relogio = new(Dados.Hoje);
    private readonly ClienteService _service;

    public ClienteServiceTests()
    {
        var provider = new ServiceCollection()
            .AddApplication()
            .AddSingleton<IClienteRepository>(_repositorio)
            .AddSingleton<IAuditoriaDeAcesso>(_auditoria)
            .AddSingleton<IRelogio>(_relogio)
            .BuildServiceProvider();
        _service = provider.GetRequiredService<ClienteService>();
    }

    [Fact]
    public async Task Cadastrar_devolve_cliente_com_score()
    {
        var resposta = (await _service.CadastrarAsync(Dados.Cadastro(rendaAnual: 150_000m, dataNascimento: new DateOnly(1980, 1, 1)), null, default)).Value.Cliente;

        Assert.Equal(Dados.CpfValido, resposta.Cpf);
        Assert.Equal(500, resposta.Score.Valor);
        Assert.Equal("BOM", resposta.Score.Classificacao);
        Assert.Equal([new ComposicaoScoreResponse("rendaAnual", 300), new ComposicaoScoreResponse("idade", 200)], resposta.Score.Composicao);
    }

    [Fact]
    public async Task Score_acompanha_o_aniversario_sem_ninguem_mexer_no_cadastro()
    {
        await _service.CadastrarAsync(Dados.Cadastro(rendaAnual: 85_000m, dataNascimento: Dados.Hoje.AddYears(-41).AddDays(1)), null, default);
        Assert.Equal(350, (await _service.ObterAsync(Dados.CpfValido, default)).Value.Score.Valor);

        _relogio.Data = Dados.Hoje.AddDays(1);

        Assert.Equal(400, (await _service.ObterAsync(Dados.CpfValido, default)).Value.Score.Valor);
        Assert.Equal("BOM", Assert.Single((await _service.ListarAsync(new ListarClientesRequest(), default)).Value.Clientes).Score.Classificacao);
    }

    [Fact]
    public async Task Cadastrar_cpf_repetido_devolve_conflito_mesmo_com_mascara_diferente()
    {
        await _service.CadastrarAsync(Dados.Cadastro(cpf: "52998224725"), null, default);

        Assert.IsType<CpfJaCadastrado>((await _service.CadastrarAsync(Dados.Cadastro(cpf: "529.982.247-25"), null, default)).Error);
    }

    [Fact]
    public async Task Cadastrar_dados_invalidos_nao_persiste()
    {
        Assert.IsType<ErroDeValidacao>((await _service.CadastrarAsync(Dados.Cadastro(rendaAnual: -1m), null, default)).Error);

        Assert.Empty((await _service.ListarAsync(new ListarClientesRequest(), default)).Value.Clientes);
    }

    [Fact]
    public async Task Obter_por_cpf_aceita_mascara()
    {
        await _service.CadastrarAsync(Dados.Cadastro(), null, default);

        var resposta = (await _service.ObterAsync("529.982.247-25", default)).Value;

        Assert.Equal(Dados.CpfValido, resposta.Cpf);
    }

    [Fact]
    public async Task Obter_inexistente_devolve_nao_encontrado()
    {
        Assert.IsType<ClienteNaoEncontrado>((await _service.ObterAsync(Dados.OutroCpfValido, default)).Error);
    }

    [Fact]
    public async Task Obter_com_cpf_invalido_devolve_erro_de_validacao()
    {
        var resultado = await _service.ObterAsync("abc", default);

        Assert.Contains("cpf", Assert.IsType<ErroDeValidacao>(resultado.Error).Campos.Keys);
    }

    [Fact]
    public async Task Cadastrar_com_a_mesma_chave_repete_a_resposta_e_com_outros_dados_falha()
    {
        var primeira = (await _service.CadastrarAsync(Dados.Cadastro(), "chave", default)).Value;
        var segunda = (await _service.CadastrarAsync(Dados.Cadastro(), "chave", default)).Value;
        var terceira = await _service.CadastrarAsync(Dados.Cadastro(rendaAnual: 1m), "chave", default);

        Assert.Equal((false, true), (primeira.Repetido, segunda.Repetido));
        Assert.Equal(primeira.Cliente.Score.Valor, segunda.Cliente.Score.Valor);
        Assert.IsType<ChaveDeIdempotenciaReutilizada>(terceira.Error);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(255, true)]
    [InlineData(256, false)]
    public async Task Cadastrar_valida_o_tamanho_da_chave(int tamanho, bool valida)
    {
        var resultado = await _service.CadastrarAsync(Dados.Cadastro(), new string('x', tamanho), default);

        Assert.Equal(valida, resultado.IsSuccess);
        if (!valida)
            Assert.Equal(["Idempotency-Key"], Assert.IsType<ErroDeValidacao>(resultado.Error).Campos.Keys);
    }

    [Fact]
    public async Task Excluir_remove_o_cliente()
    {
        await _service.CadastrarAsync(Dados.Cadastro(), null, default);

        Assert.True((await _service.ExcluirAsync("529.982.247-25", default)).IsSuccess);

        Assert.IsType<ClienteNaoEncontrado>((await _service.ExcluirAsync(Dados.CpfValido, default)).Error);
        Assert.IsType<ErroDeValidacao>((await _service.ExcluirAsync("123", default)).Error);
    }

    [Theory]
    [InlineData(2, 2, false)]
    [InlineData(3, 2, true)]
    [InlineData(0, 2, false)]
    public async Task Listar_so_informa_cursor_quando_ha_mais_clientes(int cadastrados, int tamanho, bool temMais)
    {
        await PopularAsync(cadastrados);

        var pagina = (await _service.ListarAsync(new ListarClientesRequest(tamanho), default)).Value;

        Assert.Equal(Math.Min(cadastrados, tamanho), pagina.Clientes.Count);
        Assert.Equal(temMais, pagina.ProximoCursor is not null);
        Assert.Equal(1, _repositorio.Leituras);
    }

    [Theory]
    [InlineData(null, ClienteService.MaximoLidoPorPagina + 1)]
    [InlineData("REGULAR", ClienteService.MaximoLidoPorPagina)]
    [InlineData("BOM", 1)]
    public async Task Listar_sem_paginacao_devolve_todos_em_uma_leitura(string? classificacao, int esperados)
    {
        await PopularAsync(ClienteService.MaximoLidoPorPagina);
        await _service.CadastrarAsync(Dados.Cadastro(rendaAnual: 150_000m), null, default);

        var pagina = (await _service.ListarAsync(new ListarClientesRequest(Classificacao: classificacao), default)).Value;

        Assert.Equal(esperados, pagina.Clientes.Count);
        Assert.Null(pagina.ProximoCursor);
        Assert.Equal(1, _repositorio.Leituras);
        Assert.Equal(esperados, Assert.Single(_auditoria.Listagens).Length);
    }

    [Fact]
    public async Task Listar_so_com_o_cursor_usa_o_tamanho_padrao()
    {
        await PopularAsync(ClienteService.TamanhoPadraoDaPagina + 2);
        var primeira = (await _service.ListarAsync(new ListarClientesRequest(1), default)).Value;

        var segunda = (await _service.ListarAsync(new ListarClientesRequest(DepoisDe: primeira.ProximoCursor), default)).Value;

        Assert.Equal(ClienteService.TamanhoPadraoDaPagina, segunda.Clientes.Count);
        Assert.NotNull(segunda.ProximoCursor);
    }

    [Fact]
    public async Task Listar_audita_so_os_clientes_devolvidos()
    {
        await PopularAsync(3);
        await _service.ListarAsync(new ListarClientesRequest(2), default);
        await _service.ListarAsync(new ListarClientesRequest(Classificacao: "BOM"), default);

        Assert.Equal([[1L, 2L]], _auditoria.Listagens);
    }

    [Fact]
    public async Task Filtro_por_classificacao_le_no_maximo_5000_por_pagina_e_continua_na_seguinte()
    {
        await PopularAsync(ClienteService.MaximoLidoPorPagina);
        await _service.CadastrarAsync(Dados.Cadastro(rendaAnual: 150_000m), null, default);

        var primeira = (await _service.ListarAsync(new ListarClientesRequest(ClienteService.TamanhoPadraoDaPagina, Classificacao: "bom"), default)).Value;
        var leituras = _repositorio.Leituras;
        var segunda = (await _service.ListarAsync(new ListarClientesRequest(Classificacao: "bom", DepoisDe: primeira.ProximoCursor), default)).Value;

        Assert.Empty(primeira.Clientes);
        Assert.Equal(ClienteService.MaximoLidoPorPagina / ClienteService.TamanhoDoLote, leituras);
        Assert.Equal(Dados.CpfValido, Assert.Single(segunda.Clientes).Cpf);
        Assert.Null(segunda.ProximoCursor);
    }

    [Fact]
    public async Task Listar_acumula_os_erros_dos_parametros()
    {
        var resultado = await _service.ListarAsync(new ListarClientesRequest(101, "x", "OTIMO", "XX"), default);

        Assert.Equal(["tamanho", "uf", "classificacao", "depoisDe"], Assert.IsType<ErroDeValidacao>(resultado.Error).Campos.Keys);
    }

    [Theory]
    [InlineData("!!")] // não é Base64
    [InlineData("")]
    [InlineData("NDI")] // "42", sem o nome
    [InlineData("eHxBbmE")] // "x|Ana"
    [InlineData("NDJ8QQBC")] // "42|A\0B"
    [InlineData("NDJ8_w")] // UTF-8 inválido
    public async Task Listar_com_cursor_adulterado_devolve_erro_de_validacao(string cursor)
    {
        var resultado = await _service.ListarAsync(new ListarClientesRequest(DepoisDe: cursor), default);

        Assert.Equal(["depoisDe"], Assert.IsType<ErroDeValidacao>(resultado.Error).Campos.Keys);
    }

    [Fact]
    public async Task Listar_aceita_nome_com_o_separador_do_cursor()
    {
        foreach (var (cpf, nome) in new[] { (Dados.CpfValido, "Ana | Érica"), (Dados.OutroCpfValido, "Bruno") })
            await _repositorio.InserirAsync(Cliente.Criar(cpf, Dados.Cliente(nome: nome), Dados.Hoje).Value, null, default);

        var primeira = (await _service.ListarAsync(new ListarClientesRequest(Tamanho: 1), default)).Value;
        var segunda = (await _service.ListarAsync(new ListarClientesRequest(Tamanho: 1, DepoisDe: primeira.ProximoCursor), default)).Value;

        Assert.Matches("^[A-Za-z0-9_-]+$", primeira.ProximoCursor);
        Assert.Equal("Bruno", Assert.Single(segunda.Clientes).Nome);
    }

    private async Task PopularAsync(int quantidade)
    {
        for (var i = 1; i <= quantidade; i++)
        {
            var cliente = Cliente.Criar(Dados.CpfDeNumero(i), Dados.Cliente(), Dados.Hoje).Value;
            Assert.True((await _repositorio.InserirAsync(cliente, null, default)).IsSuccess);
        }
    }

    [Fact]
    public async Task Atualizar_recalcula_o_score()
    {
        await _service.CadastrarAsync(Dados.Cadastro(rendaAnual: 150_000m, dataNascimento: new DateOnly(1980, 1, 1)), null, default);

        var request = new AtualizarClienteRequest("Maria Silva", "maria@exemplo.com", new DateOnly(2005, 1, 1),
            new TelefoneDto("11", "987654321"), new EnderecoDto("Rua A", "1", null, "01310100", "SP"), 30_000m);
        var resposta = (await _service.AtualizarAsync(Dados.CpfValido, request, default)).Value;

        Assert.Equal(150, resposta.Score.Valor);
        Assert.Equal("MAU", resposta.Score.Classificacao);
        Assert.Equal(30_000m, (await _service.ObterAsync(Dados.CpfValido, default)).Value.RendaAnual);
    }

    [Fact]
    public async Task Atualizar_inexistente_devolve_nao_encontrado()
    {
        Assert.IsType<ClienteNaoEncontrado>((await _service.AtualizarAsync(Dados.CpfValido, Dados.Cadastro(), default)).Error);
    }

    [Fact]
    public async Task Atualizar_com_cpf_invalido_devolve_erro_de_validacao()
    {
        Assert.IsType<ErroDeValidacao>((await _service.AtualizarAsync("000", Dados.Cadastro(), default)).Error);
    }

    [Fact]
    public async Task Atualizar_com_dados_invalidos_nao_altera_o_cliente()
    {
        await _service.CadastrarAsync(Dados.Cadastro(rendaAnual: 85_000m), null, default);

        Assert.IsType<ErroDeValidacao>((await _service.AtualizarAsync(Dados.CpfValido, Dados.Cadastro(rendaAnual: -1m), default)).Error);

        Assert.Equal(85_000m, (await _service.ObterAsync(Dados.CpfValido, default)).Value.RendaAnual);
    }

    [Theory]
    [InlineData(Classificacao.Bom, "BOM")]
    [InlineData(Classificacao.Regular, "REGULAR")]
    [InlineData(Classificacao.Mau, "MAU")]
    public void Classificacao_e_exposta_em_maiusculas(Classificacao classificacao, string esperado)
    {
        Assert.Equal(esperado, ScoreResponse.De(new Score(0, classificacao, [])).Classificacao);
    }

    [Fact]
    public void Classificacao_desconhecida_e_erro_de_programacao()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ScoreResponse.De(new Score(0, (Classificacao)99, [])));
    }
}
