using ClienteScore.Application;
using ClienteScore.Infrastructure.Persistencia;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ClienteScore.Infrastructure;

public static class DependencyInjection
{
    public const string NomeConnectionString = "ClienteScore";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(NomeConnectionString)
            ?? throw new InvalidOperationException($"Connection string '{NomeConnectionString}' não configurada.");

        services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
        services.AddSingleton<IClienteRepository, ClienteRepository>();
        services.AddSingleton<AuditoriaDeAcesso>();
        services.AddSingleton<IAuditoriaDeAcesso>(sp => sp.GetRequiredService<AuditoriaDeAcesso>());
        services.AddSingleton<MigradorDeBanco>();

        var fuso = TimeZoneInfo.FindSystemTimeZoneById(configuration["FusoHorarioDeNegocio"] ?? "America/Sao_Paulo");
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IRelogio>(sp => new RelogioDeNegocio(sp.GetRequiredService<TimeProvider>(), fuso));

        return services;
    }
}
