using System.Text;
using ClienteScore.Api.Logs;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ClienteScore.IntegrationTests;

public sealed class LogMascaradoTests
{
    [Theory]
    [InlineData("GET /api/clientes/52998224725", "GET /api/clientes/***.***.***-25")]
    [InlineData("CPF 529.982.247-25 repetido", "CPF ***.***.***-25 repetido")]
    [InlineData("de maria.silva+x@exemplo.com.br", "de ***@exemplo.com.br")]
    [InlineData("pedido 1234567890123 em 35 ms", "pedido 1234567890123 em 35 ms")]
    public void Log_mascara_cpf_e_email(string mensagem, string esperada)
    {
        Assert.Equal(esperada, FormatadorDeLogMascarado.Mascarar(mensagem));
    }

    [Fact]
    public void Log_mascara_tambem_o_texto_da_excecao()
    {
        var excecao = new InvalidOperationException("falhou para 52998224725", new FormatException("maria@exemplo.com"));
        var registro = new LogEntry<string>(LogLevel.Error, "Teste", default, "cliente 529.982.247-25", excecao, (estado, _) => estado);
        var saida = new StringBuilder();
        using var escritor = new StringWriter(saida);

        new FormatadorDeLogMascarado().Write(registro, null, escritor);

        var texto = saida.ToString();
        Assert.Contains("Error Teste: cliente ***.***.***-25", texto, StringComparison.Ordinal);
        Assert.Contains("falhou para ***.***.***-25", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("maria", texto, StringComparison.Ordinal);
    }
}
