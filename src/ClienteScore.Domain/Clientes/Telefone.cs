using ClienteScore.Domain.Comum;

namespace ClienteScore.Domain.Clientes;

public sealed record Telefone(string Ddd, string Numero)
{
    internal static Telefone? Criar(DadosTelefone? dados, ErrosDeValidacao erros)
    {
        if (dados is null)
        {
            erros.Adicionar("telefone", "O telefone é obrigatório.");
            return null;
        }

        var ddd = Texto.SomenteDigitos(dados.Ddd);
        var numero = Texto.SomenteDigitos(dados.Numero);
        var valido = true;

        if (ddd is null || ddd.Length != 2 || ddd[0] == '0' || ddd[1] == '0')
        {
            erros.Adicionar("telefone.ddd", "O DDD deve ter 2 dígitos (11 a 99, sem zero).");
            valido = false;
        }

        if (numero is null || numero.Length is not (8 or 9))
        {
            erros.Adicionar("telefone.numero", "O número deve ter 8 ou 9 dígitos.");
            valido = false;
        }

        return valido ? new Telefone(ddd!, numero!) : null;
    }
}
