namespace ClienteScore.Domain.Comum;

public abstract record Erro(string Mensagem);

public sealed record ErroDeValidacao(IReadOnlyDictionary<string, string[]> Campos)
    : Erro("Um ou mais campos são inválidos.")
{
    public static ErroDeValidacao ParaCampo(string campo, string mensagem) =>
        new(new Dictionary<string, string[]> { [campo] = [mensagem] });
}

public sealed record ClienteNaoEncontrado(string Cpf)
    : Erro($"Cliente com CPF {Cpf} não encontrado.");

public sealed record CpfJaCadastrado(string Cpf)
    : Erro($"Já existe um cliente cadastrado com o CPF {Cpf}.");

public sealed record ChaveDeIdempotenciaReutilizada()
    : Erro("Esta Idempotency-Key já foi usada com outros dados. Use uma chave nova para cada cadastro.");
