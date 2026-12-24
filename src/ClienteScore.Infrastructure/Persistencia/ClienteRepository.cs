using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ClienteScore.Application;
using ClienteScore.Domain.Clientes;
using ClienteScore.Domain.Comum;
using Npgsql;
using NpgsqlTypes;

namespace ClienteScore.Infrastructure.Persistencia;

public sealed class ClienteRepository(NpgsqlDataSource dataSource, AuditoriaDeAcesso auditoria) : IClienteRepository
{
    private const string ViolacaoDeUnicidade = "23505";

    private const string Colunas = """
        id, cpf, nome, email, data_nascimento,
        telefone_ddd, telefone_numero,
        endereco_logradouro, endereco_numero, endereco_complemento, endereco_cep, endereco_uf,
        renda_anual
        """;

    public async Task<Cliente?> ObterPorCpfAsync(Cpf cpf, CancellationToken ct)
    {
        await using var comando = dataSource.CreateCommand($"""
            WITH cliente AS (SELECT {Colunas} FROM clientes WHERE cpf = @cpf),
            {AuditoriaDeAcesso.CteDe("CONSULTA", "cliente")}
            SELECT * FROM cliente
            """);
        AdicionarCpf(comando, cpf);
        auditoria.AdicionarParametros(comando);

        await using var reader = await comando.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? Mapear(reader).Cliente : null;
    }

    public async Task<IReadOnlyList<ClienteRegistrado>> ListarPaginaAsync(ConsultaDeClientes consulta, CancellationToken ct)
    {
        var filtros = new List<string>();
        if (consulta.Uf is not null)
            filtros.Add("endereco_uf = @uf");
        if (consulta.DepoisDe is not null)
            filtros.Add("(nome, id) > (@nome, @id)");

        var where = filtros.Count == 0 ? "" : $"WHERE {string.Join(" AND ", filtros)}";
        var limite = consulta.Limite is null ? "" : "LIMIT @limite";
        await using var comando = dataSource.CreateCommand($"SELECT {Colunas} FROM clientes {where} ORDER BY nome, id {limite}");
        if (consulta.Limite is not null)
            comando.Parameters.Add(new NpgsqlParameter("limite", NpgsqlDbType.Integer) { Value = consulta.Limite });
        if (consulta.Uf is not null)
            comando.Parameters.Add(new NpgsqlParameter("uf", NpgsqlDbType.Char) { Value = consulta.Uf });
        if (consulta.DepoisDe is not null)
        {
            comando.Parameters.Add(new NpgsqlParameter("nome", NpgsqlDbType.Varchar) { Value = consulta.DepoisDe.Nome });
            comando.Parameters.Add(new NpgsqlParameter("id", NpgsqlDbType.Bigint) { Value = consulta.DepoisDe.Id });
        }

        await using var reader = await comando.ExecuteReaderAsync(ct);
        var clientes = new List<ClienteRegistrado>();
        while (await reader.ReadAsync(ct))
            clientes.Add(Mapear(reader));

        return clientes;
    }

    public async Task<Result<ResultadoDaInsercao>> InserirAsync(Cliente cliente, string? chaveDeIdempotencia, CancellationToken ct)
    {
        await using var comando = dataSource.CreateCommand($"""
            WITH novo AS (
                INSERT INTO clientes (cpf, nome, email, data_nascimento,
                                      telefone_ddd, telefone_numero,
                                      endereco_logradouro, endereco_numero, endereco_complemento, endereco_cep, endereco_uf,
                                      renda_anual)
                VALUES (@cpf, @nome, @email, @data_nascimento,
                        @telefone_ddd, @telefone_numero,
                        @endereco_logradouro, @endereco_numero, @endereco_complemento, @endereco_cep, @endereco_uf,
                        @renda_anual)
                RETURNING id
            ),
            idempotencia AS (
                INSERT INTO chaves_idempotencia (chave, impressao, cliente_id)
                SELECT @chave, @impressao, id FROM novo WHERE @chave IS NOT NULL
            ),
            {AuditoriaDeAcesso.CteDe("CADASTRO", "novo")}
            SELECT id FROM novo
            """);
        var impressao = ImpressaoDigital(cliente);
        AdicionarCpf(comando, cliente.Cpf);
        comando.Parameters.Add(new NpgsqlParameter("chave", NpgsqlDbType.Varchar) { Value = (object?)chaveDeIdempotencia ?? DBNull.Value });
        comando.Parameters.Add(new NpgsqlParameter("impressao", NpgsqlDbType.Bytea) { Value = impressao });
        AdicionarDados(comando, cliente);
        auditoria.AdicionarParametros(comando);

        try
        {
            await comando.ExecuteNonQueryAsync(ct);
            return Result.Success(ResultadoDaInsercao.Inserido);
        }
        catch (PostgresException ex) when (ex.SqlState == ViolacaoDeUnicidade)
        {
            var impressaoOriginal = chaveDeIdempotencia is null ? null : await ObterImpressaoAsync(chaveDeIdempotencia, ct);
            if (impressaoOriginal is null)
                return Result.Failure<ResultadoDaInsercao>(new CpfJaCadastrado(cliente.Cpf.Digitos));

            return impressaoOriginal.AsSpan().SequenceEqual(impressao)
                ? Result.Success(ResultadoDaInsercao.JaProcessado)
                : Result.Failure<ResultadoDaInsercao>(new ChaveDeIdempotenciaReutilizada());
        }
    }

    public async Task<bool> AtualizarAsync(Cliente cliente, CancellationToken ct)
    {
        await using var comando = dataSource.CreateCommand($"""
            WITH alterado AS (
                UPDATE clientes SET
                    nome = @nome,
                    email = @email,
                    data_nascimento = @data_nascimento,
                    telefone_ddd = @telefone_ddd,
                    telefone_numero = @telefone_numero,
                    endereco_logradouro = @endereco_logradouro,
                    endereco_numero = @endereco_numero,
                    endereco_complemento = @endereco_complemento,
                    endereco_cep = @endereco_cep,
                    endereco_uf = @endereco_uf,
                    renda_anual = @renda_anual,
                    atualizado_em = now()
                WHERE cpf = @cpf
                RETURNING id
            ),
            {AuditoriaDeAcesso.CteDe("ATUALIZACAO", "alterado")}
            SELECT id FROM alterado
            """);
        AdicionarCpf(comando, cliente.Cpf);
        AdicionarDados(comando, cliente);
        auditoria.AdicionarParametros(comando);

        return await comando.ExecuteScalarAsync(ct) is not null;
    }

    public async Task<bool> ExcluirAsync(Cpf cpf, CancellationToken ct)
    {
        await using var comando = dataSource.CreateCommand($"""
            WITH excluido AS (DELETE FROM clientes WHERE cpf = @cpf RETURNING id),
            {AuditoriaDeAcesso.CteDe("EXCLUSAO", "excluido")}
            SELECT id FROM excluido
            """);
        AdicionarCpf(comando, cpf);
        auditoria.AdicionarParametros(comando);

        return await comando.ExecuteScalarAsync(ct) is not null;
    }

    private async Task<byte[]?> ObterImpressaoAsync(string chave, CancellationToken ct)
    {
        await using var comando = dataSource.CreateCommand("SELECT impressao FROM chaves_idempotencia WHERE chave = @chave");
        comando.Parameters.Add(new NpgsqlParameter("chave", NpgsqlDbType.Varchar) { Value = chave });
        return (byte[]?)await comando.ExecuteScalarAsync(ct);
    }

    // Os textos não têm caracteres de controle (validado no domínio), então \n separa os campos sem ambiguidade.
    private static byte[] ImpressaoDigital(Cliente c) => SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n',
        c.Cpf.Digitos, c.Nome, c.Email, c.DataNascimento.ToString("O", CultureInfo.InvariantCulture),
        c.Telefone.Ddd, c.Telefone.Numero,
        c.Endereco.Logradouro, c.Endereco.Numero, c.Endereco.Complemento, c.Endereco.Cep, c.Endereco.Uf,
        c.RendaAnual.ToString(CultureInfo.InvariantCulture))));

    private static void AdicionarCpf(NpgsqlCommand comando, Cpf cpf) =>
        comando.Parameters.Add(new NpgsqlParameter("cpf", NpgsqlDbType.Char) { Value = cpf.Digitos });

    private static void AdicionarDados(NpgsqlCommand comando, Cliente cliente)
    {
        var p = comando.Parameters;
        p.Add(new NpgsqlParameter("nome", NpgsqlDbType.Varchar) { Value = cliente.Nome });
        p.Add(new NpgsqlParameter("email", NpgsqlDbType.Varchar) { Value = cliente.Email });
        p.Add(new NpgsqlParameter("data_nascimento", NpgsqlDbType.Date) { Value = cliente.DataNascimento });
        p.Add(new NpgsqlParameter("telefone_ddd", NpgsqlDbType.Char) { Value = cliente.Telefone.Ddd });
        p.Add(new NpgsqlParameter("telefone_numero", NpgsqlDbType.Varchar) { Value = cliente.Telefone.Numero });
        p.Add(new NpgsqlParameter("endereco_logradouro", NpgsqlDbType.Varchar) { Value = cliente.Endereco.Logradouro });
        p.Add(new NpgsqlParameter("endereco_numero", NpgsqlDbType.Varchar) { Value = cliente.Endereco.Numero });
        p.Add(new NpgsqlParameter("endereco_complemento", NpgsqlDbType.Varchar) { Value = (object?)cliente.Endereco.Complemento ?? DBNull.Value });
        p.Add(new NpgsqlParameter("endereco_cep", NpgsqlDbType.Char) { Value = cliente.Endereco.Cep });
        p.Add(new NpgsqlParameter("endereco_uf", NpgsqlDbType.Char) { Value = cliente.Endereco.Uf });
        p.Add(new NpgsqlParameter("renda_anual", NpgsqlDbType.Numeric) { Value = cliente.RendaAnual });
    }

    private static ClienteRegistrado Mapear(NpgsqlDataReader r) => new(r.GetInt64(0), Cliente.Reconstituir(
        Cpf.Parse(r.GetString(1)),
        nome: r.GetString(2),
        email: r.GetString(3),
        dataNascimento: r.GetFieldValue<DateOnly>(4),
        telefone: new Telefone(r.GetString(5), r.GetString(6)),
        endereco: new Endereco(
            Logradouro: r.GetString(7),
            Numero: r.GetString(8),
            Complemento: r.IsDBNull(9) ? null : r.GetString(9),
            Cep: r.GetString(10),
            Uf: r.GetString(11)),
        rendaAnual: r.GetDecimal(12)));
}
