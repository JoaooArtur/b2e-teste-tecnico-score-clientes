using ClienteScore.Application;
using ClienteScore.Application.Clientes;
using ClienteScore.Domain.Clientes;
using ClienteScore.Domain.Comum;

namespace ClienteScore.UnitTests.Apoio;

internal sealed class RelogioFixo(DateOnly hoje) : IRelogio
{
    public DateOnly Data { get; set; } = hoje;

    public DateOnly Hoje() => Data;
}

internal sealed class RepositorioEmMemoria : IClienteRepository
{
    private readonly Dictionary<string, ClienteRegistrado> _clientes = [];
    private readonly Dictionary<string, Cliente> _chaves = [];

    public int Leituras { get; private set; }

    public Task<Cliente?> ObterPorCpfAsync(Cpf cpf, CancellationToken ct) =>
        Task.FromResult(_clientes.GetValueOrDefault(cpf.Digitos)?.Cliente);

    public Task<IReadOnlyList<ClienteRegistrado>> ListarPaginaAsync(ConsultaDeClientes consulta, CancellationToken ct)
    {
        Leituras++;
        return Task.FromResult<IReadOnlyList<ClienteRegistrado>>([.. _clientes.Values
            .Where(c => consulta.Uf is null || c.Cliente.Endereco.Uf == consulta.Uf)
            .OrderBy(c => c.Cliente.Nome, StringComparer.Ordinal).ThenBy(c => c.Id)
            .SkipWhile(c => consulta.DepoisDe is not null && c.Id != consulta.DepoisDe.Id)
            .Skip(consulta.DepoisDe is null ? 0 : 1)
            .Take(consulta.Limite ?? int.MaxValue)]);
    }

    public Task<Result<ResultadoDaInsercao>> InserirAsync(Cliente cliente, string? chaveDeIdempotencia, CancellationToken ct)
    {
        if (chaveDeIdempotencia is not null && _chaves.TryGetValue(chaveDeIdempotencia, out var original))
        {
            return Task.FromResult(original.Cpf == cliente.Cpf && original.RendaAnual == cliente.RendaAnual
                ? Result.Success(ResultadoDaInsercao.JaProcessado)
                : Result.Failure<ResultadoDaInsercao>(new ChaveDeIdempotenciaReutilizada()));
        }

        if (!_clientes.TryAdd(cliente.Cpf.Digitos, new ClienteRegistrado(_clientes.Count + 1, cliente)))
            return Task.FromResult(Result.Failure<ResultadoDaInsercao>(new CpfJaCadastrado(cliente.Cpf.Digitos)));

        if (chaveDeIdempotencia is not null)
            _chaves[chaveDeIdempotencia] = cliente;

        return Task.FromResult(Result.Success(ResultadoDaInsercao.Inserido));
    }

    public Task<bool> AtualizarAsync(Cliente cliente, CancellationToken ct)
    {
        if (!_clientes.TryGetValue(cliente.Cpf.Digitos, out var atual))
            return Task.FromResult(false);

        _clientes[cliente.Cpf.Digitos] = atual with { Cliente = cliente };
        return Task.FromResult(true);
    }

    public Task<bool> ExcluirAsync(Cpf cpf, CancellationToken ct) => Task.FromResult(_clientes.Remove(cpf.Digitos));
}

internal sealed class AuditoriaEmMemoria : IAuditoriaDeAcesso
{
    public List<long[]> Listagens { get; } = [];

    public Task RegistrarListagemAsync(IReadOnlyList<long> clienteIds, CancellationToken ct)
    {
        Listagens.Add([.. clienteIds]);
        return Task.CompletedTask;
    }
}

internal static class Dados
{
    public const string CpfValido = "52998224725";
    public const string OutroCpfValido = "11144477735";

    public static readonly DateOnly Hoje = new(2026, 6, 15);

    public static string CpfDeNumero(int numero)
    {
        var digitos = numero.ToString("D9", System.Globalization.CultureInfo.InvariantCulture);
        while (digitos.Length < 11)
        {
            var resto = digitos.Select((d, i) => (d - '0') * (digitos.Length + 1 - i)).Sum() % 11;
            digitos += resto < 2 ? 0 : 11 - resto;
        }

        return digitos;
    }

    public static DadosCliente Cliente(
        string? nome = "Maria Silva",
        string? email = "maria@exemplo.com",
        DateOnly? dataNascimento = null,
        decimal? rendaAnual = 85_000m,
        DadosTelefone? telefone = null,
        DadosEndereco? endereco = null) => new(
            nome,
            email,
            dataNascimento ?? new DateOnly(1990, 1, 10),
            telefone ?? new DadosTelefone("11", "987654321"),
            endereco ?? new DadosEndereco("Av. Paulista", "1000", "Apto 12", "01310-100", "SP"),
            rendaAnual);

    public static CadastrarClienteRequest Cadastro(string? cpf = CpfValido, decimal? rendaAnual = 85_000m, DateOnly? dataNascimento = null) => new(
        cpf,
        "Maria Silva",
        "maria@exemplo.com",
        dataNascimento ?? new DateOnly(1990, 1, 10),
        new TelefoneDto("11", "987654321"),
        new EnderecoDto("Av. Paulista", "1000", "Apto 12", "01310-100", "SP"),
        rendaAnual);
}
