using ClienteScore.Application.Clientes;
using ClienteScore.Domain.Scoring;
using ClienteScore.Domain.Scoring.Regras;
using Microsoft.Extensions.DependencyInjection;

namespace ClienteScore.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<ClienteService>();
        return services.AddScoring();
    }

    public static IServiceCollection AddScoring(this IServiceCollection services)
    {
        services.AddSingleton<IRegraDeScore, RegraRendaAnual>();
        services.AddSingleton<IRegraDeScore, RegraIdade>();

        services.AddSingleton<IClassificador, ClassificadorPadrao>();
        services.AddSingleton<ICalculadoraDeScore, CalculadoraDeScore>();
        return services;
    }
}
