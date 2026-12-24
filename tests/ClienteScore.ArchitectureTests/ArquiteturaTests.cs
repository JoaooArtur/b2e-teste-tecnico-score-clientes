using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;
using ClienteScore.Application;
using ClienteScore.Domain.Clientes;
using ClienteScore.Domain.Scoring;
using Microsoft.Extensions.DependencyInjection;

namespace ClienteScore.ArchitectureTests;

public sealed class ArquiteturaTests
{
    private static readonly string[] OrmsEQueryBuilders =
    [
        "Microsoft.EntityFrameworkCore", "Npgsql.EntityFrameworkCore", "EntityFramework", "Dapper", "NHibernate",
        "linq2db", "RepoDb", "SqlKata", "ServiceStack.OrmLite", "PetaPoco", "NPoco", "Insight.Database",
        "FreeSql", "SqlSugar", "Marten",
    ];

    [Fact]
    public void Toda_regra_de_score_esta_registrada()
    {
        Assembly[] assemblies = [typeof(IRegraDeScore).Assembly, typeof(IClienteRepository).Assembly];
        var existentes = assemblies
            .SelectMany(a => a.GetTypes())
            .Where(t => t is { IsClass: true, IsAbstract: false } && t.IsAssignableTo(typeof(IRegraDeScore)));

        using var provider = new ServiceCollection().AddApplication().BuildServiceProvider();
        var registradas = provider.GetServices<IRegraDeScore>().Select(r => r.GetType());

        Assert.Equal(existentes.OrderBy(t => t.FullName), registradas.OrderBy(t => t.FullName));
    }

    [Fact]
    public void Nenhum_orm_ou_query_builder_e_usado_nem_indiretamente()
    {
        var pacotes = Dependencias().Keys;

        Assert.Contains("Npgsql", pacotes);
        Assert.DoesNotContain(pacotes, p => OrmsEQueryBuilders.Any(orm => p.StartsWith(orm, StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public void Dominio_nao_depende_de_nenhum_pacote_ou_projeto()
    {
        Assert.Empty(Dependencias()["ClienteScore.Domain"]);
        Assert.Empty(ReferenciasForaDoSistema(typeof(Cliente).Assembly));
    }

    [Fact]
    public void Aplicacao_depende_apenas_do_dominio_e_da_abstracao_de_injecao_de_dependencia()
    {
        Assert.Equal(
            ["ClienteScore.Domain", "Microsoft.Extensions.DependencyInjection.Abstractions"],
            ReferenciasForaDoSistema(typeof(IClienteRepository).Assembly));
    }

    [Fact]
    public void Api_nao_acessa_o_repositorio_diretamente()
    {
        var tiposUsados = TiposReferenciadosPor(typeof(Program).Assembly);

        Assert.Contains("ClienteService", tiposUsados);
        Assert.DoesNotContain("IClienteRepository", tiposUsados);
        Assert.DoesNotContain("ClienteRepository", tiposUsados);
    }

    // O .deps.json lista todos os pacotes, inclusive os transitivos.
    private static Dictionary<string, string[]> Dependencias()
    {
        var arquivo = Path.Combine(AppContext.BaseDirectory, $"{typeof(ArquiteturaTests).Assembly.GetName().Name}.deps.json");
        using var json = JsonDocument.Parse(File.ReadAllText(arquivo));

        return json.RootElement.GetProperty("targets").EnumerateObject().Single().Value.EnumerateObject().ToDictionary(
            biblioteca => biblioteca.Name.Split('/')[0],
            biblioteca => biblioteca.Value.TryGetProperty("dependencies", out var dependencias)
                ? dependencias.EnumerateObject().Select(d => d.Name).ToArray()
                : [],
            StringComparer.OrdinalIgnoreCase);
    }

    // A medição de cobertura instrumenta os assemblies e acrescenta a referência a netstandard.
    private static IEnumerable<string> ReferenciasForaDoSistema(Assembly assembly) =>
        assembly.GetReferencedAssemblies()
            .Select(a => a.Name!)
            .Where(nome => nome != "netstandard" && !nome.StartsWith("System.", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);

    private static HashSet<string> TiposReferenciadosPor(Assembly assembly)
    {
        using var pe = new PEReader(File.OpenRead(assembly.Location));
        var metadados = pe.GetMetadataReader();
        return [.. metadados.TypeReferences.Select(t => metadados.GetString(metadados.GetTypeReference(t).Name))];
    }
}
