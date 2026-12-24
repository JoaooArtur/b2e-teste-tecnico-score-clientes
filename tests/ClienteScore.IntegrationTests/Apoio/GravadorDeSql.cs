using System.Collections.Concurrent;
using System.Diagnostics;

namespace ClienteScore.IntegrationTests.Apoio;

public sealed class GravadorDeSql : IDisposable
{
    private readonly ConcurrentQueue<string> _comandos = new();
    private readonly ActivityListener _listener;

    public GravadorDeSql()
    {
        _listener = new ActivityListener
        {
            ShouldListenTo = fonte => fonte.Name == "Npgsql",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = atividade =>
            {
                if (atividade.GetTagItem("db.query.text") is string sql)
                    _comandos.Enqueue(sql);
            },
        };
        ActivitySource.AddActivityListener(_listener);
    }

    public IReadOnlyList<string> Comandos => [.. _comandos];

    public void Dispose() => _listener.Dispose();
}
