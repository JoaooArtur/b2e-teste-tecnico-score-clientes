using ClienteScore.Domain.Comum;
using Microsoft.AspNetCore.Mvc;

namespace ClienteScore.Api.Erros;

internal static class ResultHttpExtensions
{
    public static IResult ParaHttp<T>(this Result<T> resultado, Func<T, IResult> sucesso) =>
        resultado.IsSuccess ? sucesso(resultado.Value) : TypedResults.Problem(Traduzir(resultado.Error));

    public static IResult ParaHttp(this Result resultado, Func<IResult> sucesso) =>
        resultado.IsSuccess ? sucesso() : TypedResults.Problem(Traduzir(resultado.Error));

    internal static ProblemDetails Traduzir(Erro erro) => erro switch
    {
        ErroDeValidacao e => new HttpValidationProblemDetails(e.Campos.ToDictionary())
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "Dados inválidos.",
            Detail = e.Mensagem,
        },
        ClienteNaoEncontrado e => Problema(StatusCodes.Status404NotFound, "Cliente não encontrado.", e.Mensagem),
        CpfJaCadastrado e => Problema(StatusCodes.Status409Conflict, "CPF já cadastrado.", e.Mensagem),
        ChaveDeIdempotenciaReutilizada e => Problema(StatusCodes.Status422UnprocessableEntity, "Chave de idempotência reutilizada.", e.Mensagem),
        _ => throw new ArgumentOutOfRangeException(nameof(erro), erro, "Erro de negócio sem tradução para HTTP."),
    };

    private static ProblemDetails Problema(int status, string titulo, string detalhe) =>
        new() { Status = status, Title = titulo, Detail = detalhe };
}
