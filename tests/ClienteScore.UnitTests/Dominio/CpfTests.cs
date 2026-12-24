using ClienteScore.Domain.Clientes;

namespace ClienteScore.UnitTests.Dominio;

public sealed class CpfTests
{
    [Theory]
    [InlineData("52998224725")]
    [InlineData("529.982.247-25")]
    [InlineData("  529.982.247-25  ")]
    [InlineData("11144477735")]
    [InlineData("00000000191")] // primeiro dígito verificador com resto < 2
    public void Aceita_cpf_valido_com_ou_sem_mascara(string entrada)
    {
        Assert.True(Cpf.TryParse(entrada, out var cpf));
        Assert.Equal(11, cpf.Digitos.Length);
        Assert.All(cpf.Digitos, c => Assert.True(char.IsAsciiDigit(c)));
    }

    [Fact]
    public void Normaliza_para_somente_digitos()
    {
        var cpf = Cpf.Parse("529.982.247-25");

        Assert.Equal("52998224725", cpf.Digitos);
        Assert.Equal("52998224725", cpf.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("52998224724")]      // 2º dígito verificador errado
    [InlineData("52998224735")]      // 1º dígito verificador errado
    [InlineData("5299822472")]       // 10 dígitos
    [InlineData("529982247250")]     // 12 dígitos
    [InlineData("11111111111")]      // dígitos repetidos passam no cálculo, mas não são CPF
    [InlineData("00000000000")]
    [InlineData("529.982.247/25")]   // separador não permitido
    [InlineData("52998224a25")]
    [InlineData("５２９９８２２４７２５")] // dígitos não ASCII
    public void Rejeita_cpf_invalido(string? entrada)
    {
        Assert.False(Cpf.TryParse(entrada, out _));
    }

    [Fact]
    public void Parse_lanca_para_cpf_invalido()
    {
        Assert.Throws<FormatException>(() => Cpf.Parse("123"));
    }

    [Fact]
    public void Cpfs_iguais_com_mascaras_diferentes_sao_iguais()
    {
        Assert.Equal(Cpf.Parse("529.982.247-25"), Cpf.Parse("52998224725"));
    }
}
