using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Console;

namespace ClienteScore.Api.Logs;

// Mascara na saída, e não em cada chamada de log, para valer também para o ASP.NET, o Npgsql e o texto das exceções.
public sealed partial class FormatadorDeLogMascarado() : ConsoleFormatter(NomeDoFormatador)
{
    public const string NomeDoFormatador = "mascarado";

    public override void Write<TState>(in LogEntry<TState> logEntry, IExternalScopeProvider? scopeProvider, TextWriter textWriter)
    {
        textWriter.WriteLine($"{DateTimeOffset.UtcNow:O} {logEntry.LogLevel} {logEntry.Category}: {Mascarar(logEntry.Formatter(logEntry.State, logEntry.Exception))}");
        if (logEntry.Exception is not null)
            textWriter.WriteLine(Mascarar(logEntry.Exception.ToString()));
    }

    internal static string Mascarar(string texto) => Email().Replace(Cpf().Replace(texto, "***.***.***-$1"), "***@$1");

    [GeneratedRegex(@"(?<!\d)\d{3}\.?\d{3}\.?\d{3}-?(\d{2})(?!\d)")]
    private static partial Regex Cpf();

    [GeneratedRegex(@"[\w.+-]+@([\w-]+(?:\.[\w-]+)+)")]
    private static partial Regex Email();
}
