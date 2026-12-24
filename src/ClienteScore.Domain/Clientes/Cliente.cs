using System.Net.Mail;
using ClienteScore.Domain.Comum;

namespace ClienteScore.Domain.Clientes;

public sealed class Cliente
{
    public const int TamanhoMaximoNome = 150;
    public const int TamanhoMaximoEmail = 254;
    public const int IdadeMaxima = 130;

    private Cliente(Cpf cpf, string nome, string email, DateOnly dataNascimento, Telefone telefone, Endereco endereco, decimal rendaAnual)
    {
        Cpf = cpf;
        Nome = nome;
        Email = email;
        DataNascimento = dataNascimento;
        Telefone = telefone;
        Endereco = endereco;

        // Escala fixa de 2 casas, para 150000 e 150000.00 serializarem igual.
        RendaAnual = rendaAnual + 0.00m;
    }

    public Cpf Cpf { get; }
    public string Nome { get; }
    public string Email { get; }
    public DateOnly DataNascimento { get; }
    public Telefone Telefone { get; }
    public Endereco Endereco { get; }
    public decimal RendaAnual { get; }

    // Não usa AddYears: ele arredonda 29/02 para 28/02, e o aniversário legal é 01/03 (Código Civil, art. 132, §3º).
    public int IdadeEm(DateOnly referencia)
    {
        var idade = referencia.Year - DataNascimento.Year;
        if ((referencia.Month, referencia.Day).CompareTo((DataNascimento.Month, DataNascimento.Day)) < 0)
            idade--;

        return idade;
    }

    public static Result<Cliente> Criar(string? cpf, DadosCliente? dados, DateOnly hoje)
    {
        var erros = new ErrosDeValidacao();
        Cpf cpfValido = default;

        if (string.IsNullOrWhiteSpace(cpf))
            erros.Adicionar("cpf", "O CPF é obrigatório.");
        else if (!Cpf.TryParse(cpf, out cpfValido))
            erros.Adicionar("cpf", "O CPF é inválido.");

        if (dados is null)
        {
            erros.Adicionar("body", "O corpo da requisição é obrigatório.");
            return Result.Failure<Cliente>(erros.ParaErro());
        }

        var nome = Texto.Obrigatorio(dados.Nome, "nome", "O nome", TamanhoMaximoNome, erros);
        var email = ValidarEmail(dados.Email, erros);
        var dataNascimento = ValidarDataNascimento(dados.DataNascimento, hoje, erros);
        var telefone = Telefone.Criar(dados.Telefone, erros);
        var endereco = Endereco.Criar(dados.Endereco, erros);
        var renda = ValidarRenda(dados.RendaAnual, erros);

        return erros.PossuiErros
            ? Result.Failure<Cliente>(erros.ParaErro())
            : Result.Success(new Cliente(cpfValido, nome!, email!, dataNascimento!.Value, telefone!, endereco!, renda!.Value));
    }

    // Não revalida: um registro antigo não pode deixar de carregar se uma regra de validação mudar.
    public static Cliente Reconstituir(Cpf cpf, string nome, string email, DateOnly dataNascimento, Telefone telefone, Endereco endereco, decimal rendaAnual) =>
        new(cpf, nome, email, dataNascimento, telefone, endereco, rendaAnual);

    private static string? ValidarEmail(string? valor, ErrosDeValidacao erros)
    {
        var email = Texto.Obrigatorio(valor, "email", "O e-mail", TamanhoMaximoEmail, erros);
        if (email is null)
            return null;

        if (!MailAddress.TryCreate(email, out var endereco)
            || endereco.Address != email
            || !endereco.Host.Contains('.', StringComparison.Ordinal))
        {
            erros.Adicionar("email", "O e-mail é inválido.");
            return null;
        }

        return email;
    }

    private static DateOnly? ValidarDataNascimento(DateOnly? valor, DateOnly hoje, ErrosDeValidacao erros)
    {
        if (valor is null)
        {
            erros.Adicionar("dataNascimento", "A data de nascimento é obrigatória.");
            return null;
        }

        if (valor > hoje)
        {
            erros.Adicionar("dataNascimento", "A data de nascimento não pode estar no futuro.");
            return null;
        }

        if (valor < hoje.AddYears(-IdadeMaxima))
        {
            erros.Adicionar("dataNascimento", $"A data de nascimento não pode ser de mais de {IdadeMaxima} anos atrás.");
            return null;
        }

        return valor;
    }

    private static decimal? ValidarRenda(decimal? valor, ErrosDeValidacao erros)
    {
        if (valor is null)
        {
            erros.Adicionar("rendaAnual", "A renda anual é obrigatória.");
            return null;
        }

        if (valor < 0)
        {
            erros.Adicionar("rendaAnual", "A renda anual não pode ser negativa.");
            return null;
        }

        if (decimal.Round(valor.Value, 2) != valor.Value)
        {
            erros.Adicionar("rendaAnual", "A renda anual deve ter no máximo 2 casas decimais.");
            return null;
        }

        if (valor >= 10_000_000_000_000m)
        {
            erros.Adicionar("rendaAnual", "A renda anual excede o valor máximo suportado.");
            return null;
        }

        return valor;
    }
}
