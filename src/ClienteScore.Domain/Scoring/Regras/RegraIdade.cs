namespace ClienteScore.Domain.Scoring.Regras;

public sealed class RegraIdade : IRegraDeScore
{
    public const int LimiteSuperior = 40;
    public const int LimiteInferior = 25;

    public string Nome => "idade";

    public int Pontuar(ContextoScore contexto) => contexto.Idade switch
    {
        > LimiteSuperior => 200,
        >= LimiteInferior => 150,
        _ => 50,
    };
}
