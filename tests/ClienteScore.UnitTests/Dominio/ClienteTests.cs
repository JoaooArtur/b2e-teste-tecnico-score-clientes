using ClienteScore.Domain.Clientes;
using ClienteScore.Domain.Comum;
using ClienteScore.UnitTests.Apoio;

namespace ClienteScore.UnitTests.Dominio;

public sealed class ClienteTests
{
    private static readonly DateOnly Hoje = Dados.Hoje;

    [Fact]
    public void Cria_cliente_valido_normalizando_os_campos()
    {
        var cliente = Cliente.Criar(
            "529.982.247-25",
            Dados.Cliente(
                nome: "  Maria Silva  ",
                email: " maria@exemplo.com ",
                telefone: new DadosTelefone("(11)", "98765-4321"),
                endereco: new DadosEndereco(" Av. Paulista ", "1000", "   ", "01310-100", " sp "),
                rendaAnual: 85_000m),
            Hoje).Value;

        Assert.Equal("52998224725", cliente.Cpf.Digitos);
        Assert.Equal("Maria Silva", cliente.Nome);
        Assert.Equal("maria@exemplo.com", cliente.Email);
        Assert.Equal(new Telefone("11", "987654321"), cliente.Telefone);
        Assert.Equal(new Endereco("Av. Paulista", "1000", null, "01310100", "SP"), cliente.Endereco);
        Assert.Equal("85000.00", cliente.RendaAnual.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Acumula_todos_os_erros_em_um_unico_resultado()
    {
        var dados = new DadosCliente(
            Nome: null,
            Email: "invalido",
            DataNascimento: Hoje.AddDays(1),
            Telefone: new DadosTelefone("1", "123"),
            Endereco: new DadosEndereco("", null, null, "123", "XYZ"),
            RendaAnual: -1m);

        var erros = ErrosDe(Cliente.Criar("123", dados, Hoje));

        Assert.Equal(
            ["cpf", "nome", "email", "dataNascimento", "telefone.ddd", "telefone.numero",
             "endereco.logradouro", "endereco.numero", "endereco.cep", "endereco.uf", "rendaAnual"],
            erros.Keys);
    }

    [Theory]
    [InlineData(null, "O CPF é obrigatório.")]
    [InlineData("  ", "O CPF é obrigatório.")]
    [InlineData("12345678900", "O CPF é inválido.")]
    public void Valida_cpf(string? cpf, string mensagem)
    {
        var erros = ErrosDe(Cliente.Criar(cpf, Dados.Cliente(), Hoje));
        Assert.Equal([mensagem], erros["cpf"]);
    }

    [Fact]
    public void Data_de_nascimento_hoje_e_valida_e_amanha_nao()
    {
        Assert.Equal(Hoje, Cliente.Criar(Dados.CpfValido, Dados.Cliente(dataNascimento: Hoje), Hoje).Value.DataNascimento);

        var erros = ErrosDe(Cliente.Criar(Dados.CpfValido, Dados.Cliente(dataNascimento: Hoje.AddDays(1)), Hoje));
        Assert.Equal(["A data de nascimento não pode estar no futuro."], erros["dataNascimento"]);
    }

    [Fact]
    public void Data_de_nascimento_aceita_no_maximo_130_anos()
    {
        var limite = Hoje.AddYears(-Cliente.IdadeMaxima);
        Assert.True(Cliente.Criar(Dados.CpfValido, Dados.Cliente(dataNascimento: limite), Hoje).IsSuccess);

        var erros = ErrosDe(Cliente.Criar(Dados.CpfValido, Dados.Cliente(dataNascimento: limite.AddDays(-1)), Hoje));
        Assert.Equal(["A data de nascimento não pode ser de mais de 130 anos atrás."], erros["dataNascimento"]);
    }

    [Theory]
    [InlineData("Ma\0ria")]
    [InlineData("Ma\nria")]
    [InlineData("Ma\u0085ria")]
    public void Textos_nao_aceitam_caracteres_de_controle(string texto)
    {
        var dados = Dados.Cliente(nome: texto, email: texto + "@exemplo.com", endereco: new DadosEndereco(texto, texto, texto, "01310100", "SP"));

        var erros = ErrosDe(Cliente.Criar(Dados.CpfValido, dados, Hoje));

        Assert.Equal(["nome", "email", "endereco.logradouro", "endereco.numero", "endereco.complemento"], erros.Keys);
        Assert.Equal(["O nome contém caracteres não permitidos."], erros["nome"]);
    }

    [Fact]
    public void Texto_so_com_caracteres_invisiveis_conta_como_vazio()
    {
        var erros = ErrosDe(Cliente.Criar(Dados.CpfValido, Dados.Cliente(nome: "\u200B \u200B"), Hoje));
        Assert.Equal(["O nome é obrigatório."], erros["nome"]);

        var endereco = new DadosEndereco("Rua A", "1", "\u200B", "01310100", "SP");
        Assert.Null(Cliente.Criar(Dados.CpfValido, Dados.Cliente(endereco: endereco), Hoje).Value.Endereco.Complemento);
    }

    [Fact]
    public void Data_de_nascimento_e_obrigatoria()
    {
        var dados = Dados.Cliente() with { DataNascimento = null };
        var erros = ErrosDe(Cliente.Criar(Dados.CpfValido, dados, Hoje));
        Assert.Contains("dataNascimento", erros.Keys);
    }

    [Theory]
    [InlineData("0", true)]
    [InlineData("0.01", true)]
    [InlineData("9999999999999.99", true)]
    [InlineData("-0.01", false)]
    [InlineData("100.001", false)]
    [InlineData("10000000000000", false)]
    public void Valida_renda_anual(string renda, bool valida)
    {
        var dados = Dados.Cliente(rendaAnual: decimal.Parse(renda, System.Globalization.CultureInfo.InvariantCulture));

        if (valida)
        {
            Assert.True(Cliente.Criar(Dados.CpfValido, dados, Hoje).IsSuccess);
        }
        else
        {
            var erros = ErrosDe(Cliente.Criar(Dados.CpfValido, dados, Hoje));
            Assert.Contains("rendaAnual", erros.Keys);
        }
    }

    [Fact]
    public void Renda_anual_e_obrigatoria()
    {
        var erros = ErrosDe(Cliente.Criar(Dados.CpfValido, Dados.Cliente() with { RendaAnual = null }, Hoje));
        Assert.Equal(["A renda anual é obrigatória."], erros["rendaAnual"]);
    }

    [Theory]
    [InlineData("maria@exemplo.com", true)]
    [InlineData("maria.silva+tag@sub.exemplo.com.br", true)]
    [InlineData("maria", false)]
    [InlineData("maria@", false)]
    [InlineData("maria@localhost", false)]
    [InlineData("Maria <maria@exemplo.com>", false)]
    [InlineData("", false)]
    public void Valida_email(string email, bool valido)
    {
        var resultado = Cliente.Criar(Dados.CpfValido, Dados.Cliente(email: email), Hoje);

        if (valido)
            Assert.Equal(email, resultado.Value.Email);
        else
            Assert.Contains("email", ErrosDe(resultado).Keys);
    }

    [Fact]
    public void Valida_tamanho_maximo_dos_textos()
    {
        var dados = Dados.Cliente(
            nome: new string('a', Cliente.TamanhoMaximoNome + 1),
            email: new string('a', 250) + "@x.com",
            endereco: new DadosEndereco(
                new string('a', Endereco.TamanhoMaximoLogradouro + 1),
                new string('1', Endereco.TamanhoMaximoNumero + 1),
                new string('a', Endereco.TamanhoMaximoComplemento + 1),
                "01310100",
                "SP"));

        var erros = ErrosDe(Cliente.Criar(Dados.CpfValido, dados, Hoje));

        Assert.Equal(["nome", "email", "endereco.logradouro", "endereco.numero", "endereco.complemento"], erros.Keys);
    }

    [Theory]
    [InlineData("11", "12345678", true)]   // fixo
    [InlineData("99", "912345678", true)]  // celular
    [InlineData("01", "912345678", false)] // DDD começando com 0
    [InlineData("10", "912345678", false)] // DDD terminando com 0
    [InlineData("111", "912345678", false)]
    [InlineData("11", "1234567", false)]
    [InlineData("11", "1234567890", false)]
    [InlineData("1a", "912345678", false)]
    [InlineData("()", "-", false)]
    [InlineData(null, null, false)]
    public void Valida_telefone(string? ddd, string? numero, bool valido)
    {
        var resultado = Cliente.Criar(Dados.CpfValido, Dados.Cliente(telefone: new DadosTelefone(ddd, numero)), Hoje);

        if (valido)
            Assert.Equal(new Telefone(ddd!, numero!), resultado.Value.Telefone);
        else
            Assert.Contains(ErrosDe(resultado).Keys, k => k.StartsWith("telefone.", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("01310100", true)]
    [InlineData("01.310-100", true)]
    [InlineData("0131010", false)]
    [InlineData("013101000", false)]
    [InlineData("0131010a", false)]
    [InlineData(null, false)]
    public void Valida_cep(string? cep, bool valido)
    {
        var resultado = Cliente.Criar(Dados.CpfValido, Dados.Cliente(endereco: new DadosEndereco("Rua A", "1", null, cep, "SP")), Hoje);

        if (valido)
            Assert.Equal("01310100", resultado.Value.Endereco.Cep);
        else
            Assert.Equal(["O CEP deve ter 8 dígitos."], ErrosDe(resultado)["endereco.cep"]);
    }

    [Theory]
    [InlineData("SP", null)]
    [InlineData("df", null)]
    [InlineData("S", "A UF deve ter 2 caracteres.")]
    [InlineData("SPO", "A UF deve ter 2 caracteres.")]
    [InlineData(null, "A UF deve ter 2 caracteres.")]
    [InlineData("XX", "'XX' não é uma UF brasileira válida.")]
    public void Valida_uf(string? uf, string? erro)
    {
        var resultado = Cliente.Criar(Dados.CpfValido, Dados.Cliente(endereco: new DadosEndereco("Rua A", "1", null, "01310100", uf)), Hoje);

        if (erro is null)
            Assert.Equal(uf!.ToUpperInvariant(), resultado.Value.Endereco.Uf);
        else
            Assert.Equal([erro], ErrosDe(resultado)["endereco.uf"]);
    }

    [Fact]
    public void Telefone_e_endereco_sao_obrigatorios()
    {
        var dados = new DadosCliente("Maria", "maria@exemplo.com", new DateOnly(1990, 1, 1), null, null, 1000m);

        var erros = ErrosDe(Cliente.Criar(Dados.CpfValido, dados, Hoje));

        Assert.Equal(["telefone", "endereco"], erros.Keys);
    }

    [Fact]
    public void Corpo_nulo_vira_erro_de_validacao()
    {
        var erros = ErrosDe(Cliente.Criar(Dados.CpfValido, null!, Hoje));
        Assert.Contains("body", erros.Keys);
    }

    [Theory]
    [InlineData("2000-06-15", "2026-06-15", 26)] // aniversário hoje: já fez
    [InlineData("2000-06-16", "2026-06-15", 25)] // aniversário amanhã: ainda não fez
    [InlineData("2000-02-29", "2026-02-28", 25)] // nascido em 29/02, ano não bissexto: faz em 01/03
    [InlineData("2000-02-29", "2026-03-01", 26)]
    [InlineData("2026-06-15", "2026-06-15", 0)]
    public void Calcula_idade_em_anos_completos(string nascimento, string referencia, int idadeEsperada)
    {
        var hoje = DateOnly.Parse(referencia, System.Globalization.CultureInfo.InvariantCulture);
        var cliente = Cliente.Criar(Dados.CpfValido, Dados.Cliente(dataNascimento: DateOnly.Parse(nascimento, System.Globalization.CultureInfo.InvariantCulture)), hoje).Value;

        Assert.Equal(idadeEsperada, cliente.IdadeEm(hoje));
    }

    [Fact]
    public void ErroDeValidacao_ParaCampo_cria_erro_de_um_campo()
    {
        Assert.Equal(["inválido"], ErroDeValidacao.ParaCampo("cpf", "inválido").Campos["cpf"]);
    }

    private static IReadOnlyDictionary<string, string[]> ErrosDe(Result<Cliente> resultado)
    {
        Assert.True(resultado.IsFailure);
        return Assert.IsType<ErroDeValidacao>(resultado.Error).Campos;
    }
}
