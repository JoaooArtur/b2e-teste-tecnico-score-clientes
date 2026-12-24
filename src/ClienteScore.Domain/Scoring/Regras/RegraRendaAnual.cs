namespace ClienteScore.Domain.Scoring.Regras;

public sealed class RegraRendaAnual : IRegraDeScore
{
    public const decimal LimiteSuperior = 120_000m;
    public const decimal LimiteInferior = 60_000m;

    public string Nome => "rendaAnual";

    public int Pontuar(ContextoScore contexto) => contexto.Cliente.RendaAnual switch
    {
        > LimiteSuperior => 300,
        >= LimiteInferior => 200,
        _ => 100,
    };
}
