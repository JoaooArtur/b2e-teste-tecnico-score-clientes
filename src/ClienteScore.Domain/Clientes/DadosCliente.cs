namespace ClienteScore.Domain.Clientes;

public sealed record DadosCliente(
    string? Nome,
    string? Email,
    DateOnly? DataNascimento,
    DadosTelefone? Telefone,
    DadosEndereco? Endereco,
    decimal? RendaAnual);

public sealed record DadosTelefone(string? Ddd, string? Numero);

public sealed record DadosEndereco(
    string? Logradouro,
    string? Numero,
    string? Complemento,
    string? Cep,
    string? Uf);
