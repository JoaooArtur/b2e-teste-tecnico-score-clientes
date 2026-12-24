using ClienteScore.Domain.Clientes;

namespace ClienteScore.Domain.Scoring;

public interface ICalculadoraDeScore
{
    Score Calcular(Cliente cliente, DateOnly dataReferencia);
}

public sealed class CalculadoraDeScore : ICalculadoraDeScore
{
    private readonly IReadOnlyList<IRegraDeScore> _regras;
    private readonly IClassificador _classificador;

    public CalculadoraDeScore(IEnumerable<IRegraDeScore> regras, IClassificador classificador)
    {
        _regras = [.. regras];
        _classificador = classificador;

        if (_regras.Count == 0)
            throw new ArgumentException("Ao menos uma regra de score deve ser registrada.", nameof(regras));

        var duplicadas = _regras.GroupBy(r => r.Nome, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (duplicadas.Count > 0)
            throw new ArgumentException($"Regras de score com nome repetido: {string.Join(", ", duplicadas)}.", nameof(regras));
    }

    public Score Calcular(Cliente cliente, DateOnly dataReferencia)
    {
        var contexto = new ContextoScore(cliente, dataReferencia);
        var composicao = _regras.Select(r => new PontuacaoDaRegra(r.Nome, r.Pontuar(contexto))).ToList();
        var total = composicao.Sum(p => p.Pontos);
        return new Score(total, _classificador.Classificar(total), composicao);
    }
}
