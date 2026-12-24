using System.Reflection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace ClienteScore.Infrastructure.Persistencia;

public sealed class MigradorDeBanco(NpgsqlDataSource dataSource, ILogger<MigradorDeBanco> logger)
{
    private const long ChaveDoLock = 7_402_118_335; // arbitrária, só precisa ser estável

    public async Task MigrarAsync(CancellationToken ct = default)
    {
        await using var conexao = await dataSource.OpenConnectionAsync(ct);

        await ExecutarAsync(conexao, null, "SELECT pg_advisory_lock(@chave)", ct, ("chave", ChaveDoLock));
        try
        {
            await ExecutarAsync(conexao, null, """
                CREATE TABLE IF NOT EXISTS schema_migrations (
                    versao      text        PRIMARY KEY,
                    aplicada_em timestamptz NOT NULL DEFAULT now()
                )
                """, ct);

            var aplicadas = await ListarAplicadasAsync(conexao, ct);
            foreach (var (versao, sql) in CarregarScripts())
            {
                if (aplicadas.Contains(versao))
                    continue;

                await using var transacao = await conexao.BeginTransactionAsync(ct);
                await ExecutarAsync(conexao, transacao, sql, ct);
                await ExecutarAsync(conexao, transacao, "INSERT INTO schema_migrations (versao) VALUES (@versao)", ct, ("versao", versao));
                await transacao.CommitAsync(ct);
                logger.LogInformation("Migração {Versao} aplicada.", versao);
            }
        }
        finally
        {
            await ExecutarAsync(conexao, null, "SELECT pg_advisory_unlock(@chave)", CancellationToken.None, ("chave", ChaveDoLock));
        }
    }

    internal static IReadOnlyList<(string Versao, string Sql)> CarregarScripts()
    {
        var assembly = typeof(MigradorDeBanco).Assembly;
        const string prefixo = "ClienteScore.Infrastructure.Persistencia.Migracoes.";

        return [.. assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(prefixo, StringComparison.Ordinal) && n.EndsWith(".sql", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .Select(n => (Versao: n[prefixo.Length..^".sql".Length], Sql: Ler(assembly, n)))];
    }

    private static string Ler(Assembly assembly, string recurso)
    {
        using var stream = assembly.GetManifestResourceStream(recurso)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static async Task<HashSet<string>> ListarAplicadasAsync(NpgsqlConnection conexao, CancellationToken ct)
    {
        await using var comando = new NpgsqlCommand("SELECT versao FROM schema_migrations", conexao);
        await using var reader = await comando.ExecuteReaderAsync(ct);
        var versoes = new HashSet<string>(StringComparer.Ordinal);
        while (await reader.ReadAsync(ct))
        {
            versoes.Add(reader.GetString(0));
        }

        return versoes;
    }

    private static async Task ExecutarAsync(
        NpgsqlConnection conexao,
        NpgsqlTransaction? transacao,
        string sql,
        CancellationToken ct,
        params (string Nome, object Valor)[] parametros)
    {
        await using var comando = new NpgsqlCommand(sql, conexao, transacao);
        foreach (var (nome, valor) in parametros)
        {
            comando.Parameters.AddWithValue(nome, valor);
        }

        await comando.ExecuteNonQueryAsync(ct);
    }
}
