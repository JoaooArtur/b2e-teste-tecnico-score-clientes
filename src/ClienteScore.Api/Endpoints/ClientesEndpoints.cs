using System.Globalization;
using ClienteScore.Api.Erros;
using ClienteScore.Application.Clientes;
using Microsoft.AspNetCore.Mvc;

namespace ClienteScore.Api.Endpoints;

public static class ClientesEndpoints
{
    public static IEndpointRouteBuilder MapClientesEndpoints(this IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup("/api/clientes")
            .WithTags("Clientes")
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        grupo.MapPost("/", CadastrarAsync)
            .WithName("CadastrarCliente")
            .WithSummary("Cadastra um cliente e devolve o score calculado.")
            .WithDescription("Com o cabeçalho opcional `Idempotency-Key`, repetir a mesma requisição devolve o mesmo resultado (com `Idempotency-Replayed: true`) em vez de 409.")
            .Produces<ClienteResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status415UnsupportedMediaType)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        grupo.MapGet("/{cpf}", ObterAsync)
            .WithName("ObterCliente")
            .WithSummary("Busca um cliente pelo CPF (com ou sem máscara), com score.")
            .Produces<ClienteResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);

        grupo.MapGet("/", ListarAsync)
            .WithName("ListarClientes")
            .WithSummary("Lista todos os clientes, ordenados por nome, com score.")
            .WithDescription("Filtros opcionais: `classificacao` (BOM, REGULAR ou MAU) e `uf`. Para paginar, informe `tamanho` (1 a 100): o cabeçalho `Link` (rel=\"next\") traz a próxima página; quando ele não vem, a lista acabou. Ao paginar com o filtro de classificação, uma página pode vir incompleta ou vazia e ainda ter `Link`.")
            .Produces<IReadOnlyList<ClienteResponse>>()
            .ProducesValidationProblem();

        grupo.MapPut("/{cpf}", AtualizarAsync)
            .WithName("AtualizarCliente")
            .WithSummary("Substitui os dados do cliente (o CPF não muda) e devolve o score recalculado.")
            .Produces<ClienteResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status415UnsupportedMediaType);

        grupo.MapDelete("/{cpf}", ExcluirAsync)
            .WithName("ExcluirCliente")
            .WithSummary("Exclui o cliente e todos os seus dados pessoais, sem volta (LGPD, art. 18).")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> CadastrarAsync(
        CadastrarClienteRequest request,
        [FromHeader(Name = "Idempotency-Key")] string? chaveDeIdempotencia,
        HttpResponse response,
        ClienteService service,
        CancellationToken ct)
    {
        var resultado = await service.CadastrarAsync(request, chaveDeIdempotencia, ct);
        return resultado.ParaHttp(cadastro =>
        {
            if (cadastro.Repetido)
                response.Headers["Idempotency-Replayed"] = "true";

            return TypedResults.Created($"/api/clientes/{cadastro.Cliente.Cpf}", cadastro.Cliente);
        });
    }

    private static async Task<IResult> ObterAsync(string cpf, ClienteService service, CancellationToken ct)
    {
        var resultado = await service.ObterAsync(cpf, ct);
        return resultado.ParaHttp(TypedResults.Ok);
    }

    private static async Task<IResult> ListarAsync([AsParameters] ListarClientesRequest request, HttpResponse response, ClienteService service, CancellationToken ct)
    {
        var resultado = await service.ListarAsync(request, ct);
        return resultado.ParaHttp(pagina =>
        {
            if (pagina.ProximoCursor is not null)
            {
                var query = QueryString.Create(new Dictionary<string, string?>
                {
                    ["tamanho"] = pagina.Tamanho!.Value.ToString(CultureInfo.InvariantCulture),
                    ["classificacao"] = request.Classificacao,
                    ["uf"] = request.Uf,
                    ["depoisDe"] = pagina.ProximoCursor,
                }.Where(p => p.Value is not null));
                response.Headers.Link = $"</api/clientes{query}>; rel=\"next\"";
            }

            return TypedResults.Ok(pagina.Clientes);
        });
    }

    private static async Task<IResult> AtualizarAsync(string cpf, AtualizarClienteRequest request, ClienteService service, CancellationToken ct)
    {
        var resultado = await service.AtualizarAsync(cpf, request, ct);
        return resultado.ParaHttp(TypedResults.Ok);
    }

    private static async Task<IResult> ExcluirAsync(string cpf, ClienteService service, CancellationToken ct)
    {
        var resultado = await service.ExcluirAsync(cpf, ct);
        return resultado.ParaHttp(TypedResults.NoContent);
    }
}
