using System.Security.Cryptography;

namespace ClienteScore.IntegrationTests.Apoio;

public static class GeradorDeCpf
{
    public static string Novo()
    {
        while (true)
        {
            var d = new int[11];
            for (var i = 0; i < 9; i++)
            {
                d[i] = RandomNumberGenerator.GetInt32(10);
            }

            d[9] = Digito(d, 9);
            d[10] = Digito(d, 10);

            if (d.Distinct().Count() > 1)
                return string.Concat(d);
        }
    }

    public static string ComMascara(string cpf) => $"{cpf[..3]}.{cpf[3..6]}.{cpf[6..9]}-{cpf[9..]}";

    private static int Digito(int[] d, int tamanho)
    {
        var soma = 0;
        for (var i = 0; i < tamanho; i++)
        {
            soma += d[i] * (tamanho + 1 - i);
        }

        var resto = soma % 11;
        return resto < 2 ? 0 : 11 - resto;
    }
}
