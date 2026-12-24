using ClienteScore.Domain.Clientes;

namespace ClienteScore.Domain.Scoring;

public sealed record ContextoScore(Cliente Cliente, DateOnly DataReferencia)
{
    public int Idade => Cliente.IdadeEm(DataReferencia);
}

public interface IRegraDeScore
{
    string Nome { get; }

    int Pontuar(ContextoScore contexto);
}

public enum Classificacao
{
    Mau,
    Regular,
    Bom,
}

public sealed record PontuacaoDaRegra(string Regra, int Pontos);

public sealed record Score(int Total, Classificacao Classificacao, IReadOnlyList<PontuacaoDaRegra> Composicao);
