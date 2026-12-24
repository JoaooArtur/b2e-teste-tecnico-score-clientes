using System.Globalization;
using ClienteScore.Domain.Clientes;
using ClienteScore.Domain.Scoring;
using ClienteScore.Domain.Scoring.Regras;
using ClienteScore.UnitTests.Apoio;

namespace ClienteScore.UnitTests.Dominio;

public sealed class ScoreTests
{
    private static readonly DateOnly Hoje = Dados.Hoje;

    private static ContextoScore Contexto(decimal renda = 85_000m, int idade = 30) =>
        new(Cliente.Criar(Dados.CpfValido, Dados.Cliente(rendaAnual: renda, dataNascimento: Hoje.AddYears(-idade)), Hoje).Value, Hoje);

    [Theory]
    [InlineData("0", 100)]
    [InlineData("59999.99", 100)]
    [InlineData("60000", 200)]
    [InlineData("60000.01", 200)]
    [InlineData("119999.99", 200)]
    [InlineData("120000", 200)]
    [InlineData("120000.01", 300)]
    [InlineData("1000000", 300)]
    public void Regra_de_renda_anual_respeita_as_faixas(string renda, int pontosEsperados)
    {
        var pontos = new RegraRendaAnual().Pontuar(Contexto(renda: decimal.Parse(renda, CultureInfo.InvariantCulture)));
        Assert.Equal(pontosEsperados, pontos);
    }

    [Theory]
    [InlineData(0, 50)]
    [InlineData(24, 50)]
    [InlineData(25, 150)]
    [InlineData(40, 150)]
    [InlineData(41, 200)]
    [InlineData(90, 200)]
    public void Regra_de_idade_respeita_as_faixas(int idade, int pontosEsperados)
    {
        Assert.Equal(pontosEsperados, new RegraIdade().Pontuar(Contexto(idade: idade)));
    }

    [Fact]
    public void Regra_de_idade_usa_anos_completos()
    {
        var quaseQuarentaEUm = new ContextoScore(Cliente.Criar(Dados.CpfValido, Dados.Cliente(dataNascimento: Hoje.AddYears(-41).AddDays(1)), Hoje).Value, Hoje);
        var quaseVinteECinco = new ContextoScore(Cliente.Criar(Dados.CpfValido, Dados.Cliente(dataNascimento: Hoje.AddYears(-25).AddDays(1)), Hoje).Value, Hoje);

        Assert.Equal(150, new RegraIdade().Pontuar(quaseQuarentaEUm));
        Assert.Equal(50, new RegraIdade().Pontuar(quaseVinteECinco));
    }

    [Theory]
    [InlineData(0, Classificacao.Mau)]
    [InlineData(249, Classificacao.Mau)]
    [InlineData(250, Classificacao.Regular)]
    [InlineData(399, Classificacao.Regular)]
    [InlineData(400, Classificacao.Bom)]
    [InlineData(500, Classificacao.Bom)]
    public void Classificador_respeita_as_notas_de_corte(int score, Classificacao esperada)
    {
        Assert.Equal(esperada, new ClassificadorPadrao().Classificar(score));
    }

    [Theory]
    [InlineData("150000", 50, 500, Classificacao.Bom)]
    [InlineData("150000", 30, 450, Classificacao.Bom)]
    [InlineData("150000", 20, 350, Classificacao.Regular)]
    [InlineData("80000", 50, 400, Classificacao.Bom)]
    [InlineData("80000", 30, 350, Classificacao.Regular)]
    [InlineData("80000", 20, 250, Classificacao.Regular)]
    [InlineData("30000", 50, 300, Classificacao.Regular)]
    [InlineData("30000", 30, 250, Classificacao.Regular)]
    [InlineData("30000", 20, 150, Classificacao.Mau)]
    public void Calculadora_soma_as_regras_e_classifica(string renda, int idade, int totalEsperado, Classificacao classificacaoEsperada)
    {
        var calculadora = new CalculadoraDeScore([new RegraRendaAnual(), new RegraIdade()], new ClassificadorPadrao());
        var contexto = Contexto(renda: decimal.Parse(renda, CultureInfo.InvariantCulture), idade: idade);

        var score = calculadora.Calcular(contexto.Cliente, Hoje);

        Assert.Equal(totalEsperado, score.Total);
        Assert.Equal(classificacaoEsperada, score.Classificacao);
        Assert.Equal(["rendaAnual", "idade"], score.Composicao.Select(c => c.Regra));
        Assert.Equal(score.Total, score.Composicao.Sum(c => c.Pontos));
    }

    [Fact]
    public void Nova_regra_entra_no_score_sem_mudar_a_calculadora()
    {
        var calculadora = new CalculadoraDeScore(
            [new RegraRendaAnual(), new RegraIdade(), new RegraFixa("bonus", 75)],
            new ClassificadorPadrao());

        var score = calculadora.Calcular(Contexto(renda: 30_000m, idade: 30).Cliente, Hoje);

        Assert.Equal(325, score.Total);
        Assert.Contains(new PontuacaoDaRegra("bonus", 75), score.Composicao);
    }

    [Fact]
    public void Calculadora_exige_ao_menos_uma_regra()
    {
        Assert.Throws<ArgumentException>(() => new CalculadoraDeScore([], new ClassificadorPadrao()));
    }

    [Fact]
    public void Calculadora_rejeita_regras_com_nome_repetido()
    {
        var ex = Assert.Throws<ArgumentException>(() =>
            new CalculadoraDeScore([new RegraIdade(), new RegraIdade()], new ClassificadorPadrao()));
        Assert.Contains("idade", ex.Message, StringComparison.Ordinal);
    }

    private sealed class RegraFixa(string nome, int pontos) : IRegraDeScore
    {
        public string Nome => nome;

        public int Pontuar(ContextoScore contexto) => pontos;
    }
}
