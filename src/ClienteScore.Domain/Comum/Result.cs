namespace ClienteScore.Domain.Comum;

public class Result
{
    private readonly Erro? _error;

    private protected Result(Erro? error) => _error = error;

    public bool IsSuccess => _error is null;

    public bool IsFailure => !IsSuccess;

    public Erro Error => _error ?? throw new InvalidOperationException("Um resultado de sucesso não tem erro.");

    public static Result Success() => new(null);

    public static Result Failure(Erro erro)
    {
        ArgumentNullException.ThrowIfNull(erro);
        return new(erro);
    }

    public static Result<T> Success<T>(T valor) => new(valor, null);

    public static Result<T> Failure<T>(Erro erro)
    {
        ArgumentNullException.ThrowIfNull(erro);
        return new(default, erro);
    }
}

public sealed class Result<T> : Result
{
    private readonly T? _value;

    internal Result(T? value, Erro? error)
        : base(error) => _value = value;

    public T Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException($"Um resultado de falha não tem valor. Erro: {Error.Mensagem}");
}
