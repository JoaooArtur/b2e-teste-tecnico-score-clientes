using ClienteScore.Domain.Comum;

namespace ClienteScore.UnitTests.Dominio;

public sealed class ResultTests
{
    private static readonly Erro Erro = new ClienteNaoEncontrado("52998224725");

    [Fact]
    public void Sucesso_expoe_o_valor_e_nao_tem_erro()
    {
        var resultado = Result.Success(42);

        Assert.True(resultado.IsSuccess);
        Assert.False(resultado.IsFailure);
        Assert.Equal(42, resultado.Value);
        Assert.Throws<InvalidOperationException>(() => resultado.Error);
    }

    [Fact]
    public void Falha_expoe_o_erro_e_nao_tem_valor()
    {
        var resultado = Result.Failure<int>(Erro);

        Assert.True(resultado.IsFailure);
        Assert.False(resultado.IsSuccess);
        Assert.Same(Erro, resultado.Error);
        Assert.Throws<InvalidOperationException>(() => resultado.Value);
    }

    [Fact]
    public void Falha_exige_um_erro()
    {
        Assert.Throws<ArgumentNullException>(() => Result.Failure(null!));
        Assert.Throws<ArgumentNullException>(() => Result.Failure<int>(null!));
    }
}
