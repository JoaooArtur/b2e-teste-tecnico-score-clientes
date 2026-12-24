using System.Diagnostics.CodeAnalysis;

namespace ClienteScore.Domain.Clientes;

public readonly record struct Cpf
{
    private Cpf(string digitos) => Digitos = digitos;

    public string Digitos { get; }

    public override string ToString() => Digitos;

    public static bool TryParse([NotNullWhen(true)] string? valor, out Cpf cpf)
    {
        cpf = default;
        if (string.IsNullOrWhiteSpace(valor))
            return false;

        Span<int> d = stackalloc int[11];
        var n = 0;
        foreach (var c in valor.Trim())
        {
            if (char.IsAsciiDigit(c))
            {
                if (n == 11)
                    return false;

                d[n++] = c - '0';
            }
            else if (c is not ('.' or '-'))
            {
                return false;
            }
        }

        if (n != 11 || TodosIguais(d) || !DigitosVerificadoresConferem(d))
            return false;

        cpf = new Cpf(string.Concat(d.ToArray()));
        return true;
    }

    public static Cpf Parse(string? valor) =>
        TryParse(valor, out var cpf) ? cpf : throw new FormatException($"CPF inválido: '{valor}'.");

    // 000.000.000-00, 111.111.111-11 etc. passam no cálculo dos dígitos, mas não são CPFs reais.
    private static bool TodosIguais(ReadOnlySpan<int> d)
    {
        foreach (var x in d)
        {
            if (x != d[0])
                return false;
        }

        return true;
    }

    private static bool DigitosVerificadoresConferem(ReadOnlySpan<int> d) =>
        CalcularDigito(d[..9]) == d[9] && CalcularDigito(d[..10]) == d[10];

    private static int CalcularDigito(ReadOnlySpan<int> base_)
    {
        var soma = 0;
        var peso = base_.Length + 1;
        foreach (var x in base_)
        {
            soma += x * peso--;
        }

        var resto = soma % 11;
        return resto < 2 ? 0 : 11 - resto;
    }
}
