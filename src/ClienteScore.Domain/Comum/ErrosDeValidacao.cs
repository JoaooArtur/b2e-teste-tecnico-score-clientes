namespace ClienteScore.Domain.Comum;

public sealed class ErrosDeValidacao
{
    private readonly Dictionary<string, List<string>> _erros = new(StringComparer.Ordinal);

    public bool PossuiErros => _erros.Count > 0;

    public int Quantidade => _erros.Values.Sum(m => m.Count);

    public void Adicionar(string campo, string mensagem)
    {
        if (!_erros.TryGetValue(campo, out var mensagens))
        {
            mensagens = [];
            _erros[campo] = mensagens;
        }

        mensagens.Add(mensagem);
    }

    public ErroDeValidacao ParaErro() =>
        new(_erros.ToDictionary(e => e.Key, e => e.Value.ToArray(), StringComparer.Ordinal));
}
