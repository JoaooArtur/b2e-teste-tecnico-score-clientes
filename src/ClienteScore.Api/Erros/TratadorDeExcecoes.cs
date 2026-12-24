using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace ClienteScore.Api.Erros;

public sealed class TratadorDeExcecoes(IProblemDetailsService problemDetails, ILogger<TratadorDeExcecoes> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var problema = Traduzir(exception);
        if (problema.Status >= StatusCodes.Status500InternalServerError)
            logger.LogError(exception, "Erro não tratado em {Metodo} {Caminho}", httpContext.Request.Method, httpContext.Request.Path);

        httpContext.Response.StatusCode = problema.Status!.Value;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problema,
            Exception = exception,
        });
    }

    internal static ProblemDetails Traduzir(Exception exception) => exception switch
    {
        BadHttpRequestException { InnerException: JsonException json } => Problema(
            StatusCodes.Status400BadRequest,
            "Corpo da requisição inválido.",
            json.Path is { Length: > 1 } caminho
                ? $"Valor inválido ou campo não permitido em '{caminho.TrimStart('$', '.')}'."
                : "O JSON enviado é inválido."),
        BadHttpRequestException e => Problema(e.StatusCode, "Requisição inválida.", "Um parâmetro ou o corpo da requisição está ausente ou não pôde ser lido."),

        _ => Problema(StatusCodes.Status500InternalServerError, "Erro interno.", "Ocorreu um erro inesperado. Tente novamente mais tarde."),
    };

    private static ProblemDetails Problema(int status, string titulo, string detalhe) =>
        new() { Status = status, Title = titulo, Detail = detalhe };
}
