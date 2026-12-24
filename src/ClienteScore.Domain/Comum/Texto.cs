using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace ClienteScore.Domain.Comum;

internal static class Texto
{
    public static string? SomenteDigitos(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor))
            return null;

        var digitos = new System.Text.StringBuilder(valor.Length);
        foreach (var c in valor)
        {
            if (char.IsAsciiDigit(c))
                digitos.Append(c);
            else if (c is not (' ' or '-' or '.' or '(' or ')'))
                return null;
        }

        return digitos.Length == 0 ? null : digitos.ToString();
    }

    public static string? Obrigatorio(string? valor, string campo, string rotulo, int tamanhoMaximo, ErrosDeValidacao erros)
    {
        var texto = valor?.Trim();
        if (EstaVazio(texto))
        {
            erros.Adicionar(campo, $"{rotulo} é obrigatório.");
            return null;
        }

        return ValidarConteudo(texto, campo, rotulo, tamanhoMaximo, erros);
    }

    public static string? Opcional(string? valor, string campo, string rotulo, int tamanhoMaximo, ErrosDeValidacao erros)
    {
        var texto = valor?.Trim();
        return EstaVazio(texto) ? null : ValidarConteudo(texto, campo, rotulo, tamanhoMaximo, erros);
    }

    // Caracteres de formatação, como o espaço de largura zero (U+200B), não aparecem na tela e o Trim não os remove.
    private static bool EstaVazio([NotNullWhen(false)] string? texto) =>
        texto is null || texto.All(c => char.IsWhiteSpace(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format);

    private static string? ValidarConteudo(string texto, string campo, string rotulo, int tamanhoMaximo, ErrosDeValidacao erros)
    {
        // Inclui o \0, que o PostgreSQL não aceita em texto.
        if (texto.Any(char.IsControl))
        {
            erros.Adicionar(campo, $"{rotulo} contém caracteres não permitidos.");
            return null;
        }

        if (texto.Length > tamanhoMaximo)
        {
            erros.Adicionar(campo, $"{rotulo} deve ter no máximo {tamanhoMaximo} caracteres.");
            return null;
        }

        return texto;
    }
}
