using System.Text.Json.Serialization;
using ClienteScore.Api;
using ClienteScore.Api.Endpoints;
using ClienteScore.Api.Erros;
using ClienteScore.Api.Logs;
using ClienteScore.Application;
using ClienteScore.Infrastructure;
using ClienteScore.Infrastructure.Persistencia;
using Microsoft.Extensions.Logging.Console;

const string TituloDaApi = "API de Score de Clientes";

var builder = WebApplication.CreateBuilder(args);

builder.Logging
    .ClearProviders()
    .AddConsole(o => o.FormatterName = FormatadorDeLogMascarado.NomeDoFormatador)
    .AddConsoleFormatter<FormatadorDeLogMascarado, ConsoleFormatterOptions>();

builder.Services
    .AddHttpContextAccessor()
    .AddSingleton<IContextoDeAcesso, ContextoDeAcessoHttp>()
    .AddApplication()
    .AddInfrastructure(builder.Configuration);

builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
    o.SerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
});

builder.Services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = true);
builder.Services.AddProblemDetails(o => o.CustomizeProblemDetails = ctx =>
    ctx.ProblemDetails.Extensions["traceId"] = ctx.HttpContext.TraceIdentifier);
builder.Services.AddExceptionHandler<TratadorDeExcecoes>();

builder.Services.AddOpenApi(o => o.AddDocumentTransformer((documento, _, _) =>
{
    documento.Info.Title = TituloDaApi;
    documento.Info.Version = "v1";
    return Task.CompletedTask;
}));
builder.Services.AddHealthChecks().AddCheck<BancoHealthCheck>("postgres");

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

app.MapOpenApi();
app.UseSwaggerUI(o =>
{
    o.DocumentTitle = TituloDaApi;
    o.SwaggerEndpoint("/openapi/v1.json", "v1");
});
app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
app.MapHealthChecks("/health");
app.MapClientesEndpoints();

if (app.Configuration.GetValue("Banco:MigrarAoIniciar", defaultValue: true))
    await app.Services.GetRequiredService<MigradorDeBanco>().MigrarAsync();

await app.RunAsync();

public partial class Program;
