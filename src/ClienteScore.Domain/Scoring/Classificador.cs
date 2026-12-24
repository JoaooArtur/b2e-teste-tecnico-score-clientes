namespace ClienteScore.Domain.Scoring;

public interface IClassificador
{
    Classificacao Classificar(int score);
}

public sealed class ClassificadorPadrao : IClassificador
{
    public const int MinimoBom = 400;
    public const int MinimoRegular = 250;

    public Classificacao Classificar(int score) => score switch
    {
        >= MinimoBom => Classificacao.Bom,
        >= MinimoRegular => Classificacao.Regular,
        _ => Classificacao.Mau,
    };
}
