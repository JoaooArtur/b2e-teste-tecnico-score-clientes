using ClienteScore.Domain.Clientes;
using ClienteScore.Domain.Comum;
using ClienteScore.Domain.Scoring;

namespace ClienteScore.Application.Clientes;

public sealed class ClienteService(
    IClienteRepository repositorio,
    IAuditoriaDeAcesso auditoria,
    ICalculadoraDeScore calculadora,
    IRelogio relogio)
{
    public const int TamanhoPadraoDaPagina = 50;
    public const int TamanhoMaximoDaPagina = 100;
    public const int TamanhoDoLote = 500;
    public const int MaximoLidoPorPagina = 5_000;
    public const int TamanhoMaximoDaChave = 255;

    private static readonly ErroDeValidacao CpfInvalido = ErroDeValidacao.ParaCampo("cpf", "O CPF é inválido.");
    private static readonly string[] Classificacoes = [.. Enum.GetValues<Classificacao>().Select(ScoreResponse.NomeDe)];

    public async Task<Result<CadastroResponse>> CadastrarAsync(CadastrarClienteRequest request, string? chaveDeIdempotencia, CancellationToken ct)
    {
        if (chaveDeIdempotencia is not null && (string.IsNullOrWhiteSpace(chaveDeIdempotencia) || chaveDeIdempotencia.Length > TamanhoMaximoDaChave))
            return Result.Failure<CadastroResponse>(ErroDeValidacao.ParaCampo("Idempotency-Key", $"A chave deve ter de 1 a {TamanhoMaximoDaChave} caracteres."));

        var hoje = relogio.Hoje();
        var criacao = Cliente.Criar(request.Cpf, request.ParaDominio(), hoje);
        if (criacao.IsFailure)
            return Result.Failure<CadastroResponse>(criacao.Error);

        var insercao = await repositorio.InserirAsync(criacao.Value, chaveDeIdempotencia, ct);
        if (insercao.IsFailure)
            return Result.Failure<CadastroResponse>(insercao.Error);

        // Numa repetição os dados são os mesmos, então a resposta é refeita a partir deles, sem precisar guardá-la.
        return Result.Success(new CadastroResponse(Responder(criacao.Value, hoje), Repetido: insercao.Value == ResultadoDaInsercao.JaProcessado));
    }

    public async Task<Result<ClienteResponse>> ObterAsync(string cpf, CancellationToken ct)
    {
        if (!Cpf.TryParse(cpf, out var cpfValido))
            return Result.Failure<ClienteResponse>(CpfInvalido);

        var cliente = await repositorio.ObterPorCpfAsync(cpfValido, ct);
        return cliente is null
            ? Result.Failure<ClienteResponse>(new ClienteNaoEncontrado(cpf))
            : Result.Success(Responder(cliente, relogio.Hoje()));
    }

    // O score depende das regras e da data de hoje, então a classificação é filtrada aqui.
    // Sem tamanho, a lista inteira vem numa leitura só; com ele, o filtro lê em lotes até encher a página.
    public async Task<Result<PaginaDeClientes>> ListarAsync(ListarClientesRequest request, CancellationToken ct)
    {
        var filtros = Validar(request);
        if (filtros.IsFailure)
            return Result.Failure<PaginaDeClientes>(filtros.Error);

        var (tamanho, uf, classificacao, posicao) = filtros.Value;
        var lote = tamanho is null || classificacao is null ? tamanho + 1 : TamanhoDoLote;
        var hoje = relogio.Hoje();
        var ids = new List<long>();
        var clientes = new List<ClienteResponse>();
        var lidos = 0;
        var temMais = true;

        while (temMais && clientes.Count != tamanho && lidos < MaximoLidoPorPagina)
        {
            var registros = await repositorio.ListarPaginaAsync(new ConsultaDeClientes(lote, uf, posicao), ct);
            temMais = registros.Count == lote;
            lidos += registros.Count;

            foreach (var (id, cliente) in registros)
            {
                if (clientes.Count == tamanho)
                {
                    temMais = true;
                    break;
                }

                posicao = new PosicaoNaListagem(cliente.Nome, id);
                var resposta = Responder(cliente, hoje);
                if (classificacao is not null && resposta.Score.Classificacao != classificacao)
                    continue;

                ids.Add(id);
                clientes.Add(resposta);
            }
        }

        if (ids.Count > 0)
            await auditoria.RegistrarListagemAsync(ids, ct);

        return Result.Success(new PaginaDeClientes(clientes, tamanho, temMais ? CursorDeListagem.Gerar(posicao!) : null));
    }

    public async Task<Result<ClienteResponse>> AtualizarAsync(string cpf, AtualizarClienteRequest request, CancellationToken ct)
    {
        var hoje = relogio.Hoje();
        var validacao = Cliente.Criar(cpf, request.ParaDominio(), hoje);
        if (validacao.IsFailure)
            return Result.Failure<ClienteResponse>(validacao.Error);

        var existia = await repositorio.AtualizarAsync(validacao.Value, ct);
        return existia
            ? Result.Success(Responder(validacao.Value, hoje))
            : Result.Failure<ClienteResponse>(new ClienteNaoEncontrado(cpf));
    }

    public async Task<Result> ExcluirAsync(string cpf, CancellationToken ct)
    {
        if (!Cpf.TryParse(cpf, out var cpfValido))
            return Result.Failure(CpfInvalido);

        return await repositorio.ExcluirAsync(cpfValido, ct)
            ? Result.Success()
            : Result.Failure(new ClienteNaoEncontrado(cpf));
    }

    private static Result<FiltrosDaListagem> Validar(ListarClientesRequest request)
    {
        var erros = new ErrosDeValidacao();

        var paginada = request.Tamanho is not null || request.DepoisDe is not null;
        var tamanho = paginada ? request.Tamanho ?? TamanhoPadraoDaPagina : (int?)null;
        if (tamanho is < 1 or > TamanhoMaximoDaPagina)
            erros.Adicionar("tamanho", $"O tamanho da página deve estar entre 1 e {TamanhoMaximoDaPagina}.");

        var uf = request.Uf?.Trim().ToUpperInvariant();
        if (uf is not null && !Endereco.UfsValidas.Contains(uf))
            erros.Adicionar("uf", "Deve ser a sigla de uma UF brasileira.");

        var classificacao = request.Classificacao?.Trim().ToUpperInvariant();
        if (classificacao is not null && !Classificacoes.Contains(classificacao))
            erros.Adicionar("classificacao", $"Deve ser uma destas: {string.Join(", ", Classificacoes)}.");

        var posicao = request.DepoisDe is null ? null : CursorDeListagem.Ler(request.DepoisDe);
        if (request.DepoisDe is not null && posicao is null)
            erros.Adicionar("depoisDe", "Cursor inválido. Use o endereço devolvido no cabeçalho Link.");

        return erros.PossuiErros
            ? Result.Failure<FiltrosDaListagem>(erros.ParaErro())
            : Result.Success(new FiltrosDaListagem(tamanho, uf, classificacao, posicao));
    }

    private sealed record FiltrosDaListagem(int? Tamanho, string? Uf, string? Classificacao, PosicaoNaListagem? DepoisDe);

    private ClienteResponse Responder(Cliente cliente, DateOnly hoje) =>
        ClienteResponse.De(cliente, calculadora.Calcular(cliente, hoje));
}
