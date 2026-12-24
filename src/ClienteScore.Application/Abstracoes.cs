using ClienteScore.Domain.Clientes;
using ClienteScore.Domain.Comum;

namespace ClienteScore.Application;

public interface IClienteRepository
{
    Task<Cliente?> ObterPorCpfAsync(Cpf cpf, CancellationToken ct);

    Task<IReadOnlyList<ClienteRegistrado>> ListarPaginaAsync(ConsultaDeClientes consulta, CancellationToken ct);

    Task<Result<ResultadoDaInsercao>> InserirAsync(Cliente cliente, string? chaveDeIdempotencia, CancellationToken ct);

    Task<bool> AtualizarAsync(Cliente cliente, CancellationToken ct);

    Task<bool> ExcluirAsync(Cpf cpf, CancellationToken ct);
}

public enum ResultadoDaInsercao
{
    Inserido,
    JaProcessado,
}

public sealed record ClienteRegistrado(long Id, Cliente Cliente);

public sealed record PosicaoNaListagem(string Nome, long Id);

public sealed record ConsultaDeClientes(int? Limite, string? Uf, PosicaoNaListagem? DepoisDe);

// Os demais acessos são registrados pelo próprio repositório, no mesmo comando que lê ou altera o cliente.
public interface IAuditoriaDeAcesso
{
    Task RegistrarListagemAsync(IReadOnlyList<long> clienteIds, CancellationToken ct);
}

public interface IContextoDeAcesso
{
    string Ator { get; }

    string? Origem { get; }

    string? TraceId { get; }
}

public interface IRelogio
{
    DateOnly Hoje();
}
