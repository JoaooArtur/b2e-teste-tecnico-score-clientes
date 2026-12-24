using System.Collections.Frozen;
using ClienteScore.Domain.Comum;

namespace ClienteScore.Domain.Clientes;

public sealed record Endereco(string Logradouro, string Numero, string? Complemento, string Cep, string Uf)
{
    public const int TamanhoMaximoLogradouro = 200;
    public const int TamanhoMaximoNumero = 20;
    public const int TamanhoMaximoComplemento = 100;

    public static readonly FrozenSet<string> UfsValidas = FrozenSet.ToFrozenSet(
    [
        "AC", "AL", "AP", "AM", "BA", "CE", "DF", "ES", "GO", "MA", "MT", "MS", "MG", "PA",
        "PB", "PR", "PE", "PI", "RJ", "RN", "RS", "RO", "RR", "SC", "SP", "SE", "TO",
    ], StringComparer.Ordinal);

    internal static Endereco? Criar(DadosEndereco? dados, ErrosDeValidacao erros)
    {
        if (dados is null)
        {
            erros.Adicionar("endereco", "O endereço é obrigatório.");
            return null;
        }

        var antes = erros.Quantidade;

        var logradouro = Texto.Obrigatorio(dados.Logradouro, "endereco.logradouro", "O logradouro", TamanhoMaximoLogradouro, erros);
        var numero = Texto.Obrigatorio(dados.Numero, "endereco.numero", "O número", TamanhoMaximoNumero, erros);
        var complemento = Texto.Opcional(dados.Complemento, "endereco.complemento", "O complemento", TamanhoMaximoComplemento, erros);

        var cep = Texto.SomenteDigitos(dados.Cep);
        if (cep is null || cep.Length != 8)
            erros.Adicionar("endereco.cep", "O CEP deve ter 8 dígitos.");

        var uf = dados.Uf?.Trim().ToUpperInvariant();
        if (uf is null || uf.Length != 2)
            erros.Adicionar("endereco.uf", "A UF deve ter 2 caracteres.");
        else if (!UfsValidas.Contains(uf))
            erros.Adicionar("endereco.uf", $"'{uf}' não é uma UF brasileira válida.");

        return erros.Quantidade == antes
            ? new Endereco(logradouro!, numero!, complemento, cep!, uf!)
            : null;
    }
}
