using ClienteScore.Domain.Clientes;
using ClienteScore.Domain.Scoring;

namespace ClienteScore.Application.Clientes;

public record TelefoneDto(string? Ddd, string? Numero);

public record EnderecoDto(string? Logradouro, string? Numero, string? Complemento, string? Cep, string? Uf);

public record AtualizarClienteRequest(
    string? Nome,
    string? Email,
    DateOnly? DataNascimento,
    TelefoneDto? Telefone,
    EnderecoDto? Endereco,
    decimal? RendaAnual)
{
    public DadosCliente ParaDominio() => new(
        Nome,
        Email,
        DataNascimento,
        Telefone is null ? null : new DadosTelefone(Telefone.Ddd, Telefone.Numero),
        Endereco is null ? null : new DadosEndereco(Endereco.Logradouro, Endereco.Numero, Endereco.Complemento, Endereco.Cep, Endereco.Uf),
        RendaAnual);
}

public sealed record CadastrarClienteRequest(
    string? Cpf,
    string? Nome,
    string? Email,
    DateOnly? DataNascimento,
    TelefoneDto? Telefone,
    EnderecoDto? Endereco,
    decimal? RendaAnual)
    : AtualizarClienteRequest(Nome, Email, DataNascimento, Telefone, Endereco, RendaAnual);

public sealed record CadastroResponse(ClienteResponse Cliente, bool Repetido);

public sealed record ListarClientesRequest(int? Tamanho = null, string? DepoisDe = null, string? Classificacao = null, string? Uf = null);

public sealed record ClienteResponse(
    string Cpf,
    string Nome,
    string Email,
    DateOnly DataNascimento,
    TelefoneDto Telefone,
    EnderecoDto Endereco,
    decimal RendaAnual,
    ScoreResponse Score)
{
    public static ClienteResponse De(Cliente cliente, Score score) => new(
        cliente.Cpf.Digitos,
        cliente.Nome,
        cliente.Email,
        cliente.DataNascimento,
        new TelefoneDto(cliente.Telefone.Ddd, cliente.Telefone.Numero),
        new EnderecoDto(cliente.Endereco.Logradouro, cliente.Endereco.Numero, cliente.Endereco.Complemento, cliente.Endereco.Cep, cliente.Endereco.Uf),
        cliente.RendaAnual,
        ScoreResponse.De(score));
}

public sealed record ScoreResponse(int Valor, string Classificacao, IReadOnlyList<ComposicaoScoreResponse> Composicao)
{
    public static ScoreResponse De(Score score) => new(
        score.Total,
        NomeDe(score.Classificacao),
        [.. score.Composicao.Select(p => new ComposicaoScoreResponse(p.Regra, p.Pontos))]);

    public static string NomeDe(Classificacao classificacao) => classificacao switch
    {
        Domain.Scoring.Classificacao.Bom => "BOM",
        Domain.Scoring.Classificacao.Regular => "REGULAR",
        Domain.Scoring.Classificacao.Mau => "MAU",
        _ => throw new ArgumentOutOfRangeException(nameof(classificacao), classificacao, "Classificação desconhecida."),
    };
}

public sealed record ComposicaoScoreResponse(string Regra, int Pontos);
