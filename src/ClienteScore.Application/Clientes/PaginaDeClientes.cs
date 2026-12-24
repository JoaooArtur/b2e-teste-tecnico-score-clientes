namespace ClienteScore.Application.Clientes;

public sealed record PaginaDeClientes(IReadOnlyList<ClienteResponse> Clientes, int? Tamanho, string? ProximoCursor);
