using System.Net.Http.Json;
using ClienteScore.Application.Clientes;

namespace ClienteScore.IntegrationTests.Apoio;

public static class PaginacaoExtensions
{
    public static string? ProximaPagina(this HttpResponseMessage resposta) =>
        resposta.Headers.TryGetValues("Link", out var link) ? link.Single().Split('<', '>')[1] : null;

    public static async Task<List<ClienteResponse>> ListarTodosAsync(this HttpClient client, string url)
    {
        var clientes = new List<ClienteResponse>();
        for (string? proxima = url; proxima is not null;)
        {
            var resposta = await client.GetAsync(proxima);
            resposta.EnsureSuccessStatusCode();
            clientes.AddRange((await resposta.Content.ReadFromJsonAsync<List<ClienteResponse>>())!);
            proxima = resposta.ProximaPagina();
        }

        return clientes;
    }
}
