using ClienteScore.Application;
using Npgsql;
using NpgsqlTypes;

namespace ClienteScore.Infrastructure.Persistencia;

public sealed class AuditoriaDeAcesso(NpgsqlDataSource dataSource, IContextoDeAcesso contexto) : IAuditoriaDeAcesso
{
    // Vai no mesmo comando do acesso: sem viagem extra ao banco, e nenhum acesso acontece sem registro.
    internal static string CteDe(string operacao, string origem) => $"""
        auditoria AS (
            INSERT INTO auditoria_acessos (operacao, cliente_ids, ator, origem, trace_id)
            SELECT '{operacao}', ARRAY[id], @ator, @origem, @trace_id FROM {origem}
        )
        """;

    internal void AdicionarParametros(NpgsqlCommand comando)
    {
        comando.Parameters.Add(new NpgsqlParameter("ator", NpgsqlDbType.Text) { Value = contexto.Ator });
        comando.Parameters.Add(new NpgsqlParameter("origem", NpgsqlDbType.Text) { Value = (object?)contexto.Origem ?? DBNull.Value });
        comando.Parameters.Add(new NpgsqlParameter("trace_id", NpgsqlDbType.Text) { Value = (object?)contexto.TraceId ?? DBNull.Value });
    }

    public async Task RegistrarListagemAsync(IReadOnlyList<long> clienteIds, CancellationToken ct)
    {
        await using var comando = dataSource.CreateCommand("""
            INSERT INTO auditoria_acessos (operacao, cliente_ids, ator, origem, trace_id)
            VALUES ('LISTAGEM', @cliente_ids, @ator, @origem, @trace_id)
            """);
        comando.Parameters.Add(new NpgsqlParameter("cliente_ids", NpgsqlDbType.Array | NpgsqlDbType.Bigint) { Value = clienteIds.ToArray() });
        AdicionarParametros(comando);

        await comando.ExecuteNonQueryAsync(ct);
    }
}
