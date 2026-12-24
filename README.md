# API de Score de Clientes

[![CI](https://github.com/JoaooArtur/b2e-teste-tecnico-score-clientes/actions/workflows/ci.yml/badge.svg)](https://github.com/JoaooArtur/b2e-teste-tecnico-score-clientes/actions/workflows/ci.yml)

API em C# (.NET 10) que cadastra clientes, calcula um **score de confiança** (renda anual + idade) e classifica cada um como **BOM**, **REGULAR** ou **MAU**. Usa PostgreSQL com SQL escrito à mão via driver nativo (Npgsql), sem ORM.

- Os 4 endpoints pedidos (cadastrar, buscar por CPF, listar, atualizar) e um de exclusão
- LGPD: trilha de auditoria, exclusão definitiva e logs mascarados
- 260 testes (151 unitários, 5 de arquitetura e 104 de integração com PostgreSQL real), **99,6% de cobertura de linhas e 98,6% de branches**
- Documentação interativa (OpenAPI + Swagger UI) em `/swagger`

---

## Sumário

1. [Como rodar](#como-rodar)
2. [Testes e cobertura](#testes-e-cobertura)
3. [Contrato da API](#contrato-da-api)
4. [Arquitetura](#arquitetura)
5. [Como adicionar uma regra de score](#como-adicionar-uma-regra-de-score)
6. [Banco de dados](#banco-de-dados)
7. [Proteção de dados pessoais](#proteção-de-dados-pessoais-lgpd)
8. [Casos não especificados e como tratei](#casos-não-especificados-e-como-tratei)
9. [Trade-offs](#trade-offs)
10. [O que eu faria com mais tempo](#o-que-eu-faria-com-mais-tempo)

---

## Como rodar

### Opção 1: tudo em Docker (recomendado)

Pré-requisito: Docker com Compose v2. Não precisa do .NET instalado.

```bash
docker compose up -d --build
```

| O quê | Onde |
|---|---|
| API | http://localhost:8080 |
| Documentação interativa (Swagger UI) | http://localhost:8080/swagger |
| Documento OpenAPI | http://localhost:8080/openapi/v1.json |
| Health check (inclui o banco) | http://localhost:8080/health |
| PostgreSQL | `localhost:5433` (usuário, senha e banco: `clientescore`) |

O esquema do banco é criado automaticamente quando a API sobe. Para derrubar e apagar os dados: `docker compose down -v`.

Na primeira vez o build baixa as imagens e leva alguns minutos. A API responde poucos segundos depois que o comando termina; para acompanhar, use `docker compose logs -f api`.

Se a porta 8080 ou a 5433 já estiver em uso, crie um arquivo `.env` ao lado do `docker-compose.yml` com outras portas:

```
API_PORT=8090
DB_PORT=5444
```

### Opção 2: API local, banco em Docker

Pré-requisitos: .NET SDK 10 (10.0.100 ou mais novo) e Docker.

> **IDE:** abra o `ClienteScore.slnx` no **Visual Studio 2026 (18.x)**, no Rider ou no VS Code com C# Dev Kit. O Visual Studio 2022 não carrega os projetos: o .NET 10 exige MSBuild 18, e o VS 2022 traz o MSBuild 17.14 (o erro aparece como "o SDK 'Microsoft.NET.Sdk' especificado não pôde ser encontrado").

```bash
docker compose up -d db
dotnet run --project src/ClienteScore.Api
```

A API sobe em http://localhost:5000. A connection string fica em `src/ClienteScore.Api/appsettings.json` e pode ser sobrescrita pela variável de ambiente `ConnectionStrings__ClienteScore`.

### Exemplos de chamada

O arquivo [`requests.http`](requests.http) tem todas as chamadas, prontas para o VS Code (REST Client), Rider ou Visual Studio. No Swagger também dá para chamar tudo pelo navegador. Em curl (Bash, Linux, macOS ou Git Bash; o PowerShell não aceita esta sintaxe):

```bash
# Cadastrar → 201 Created + Location: /api/clientes/52998224725
curl -X POST http://localhost:8080/api/clientes \
  -H "Content-Type: application/json" \
  -d '{
    "cpf": "529.982.247-25",
    "nome": "Maria Silva",
    "email": "maria@exemplo.com",
    "dataNascimento": "1985-03-20",
    "telefone": { "ddd": "11", "numero": "987654321" },
    "endereco": { "logradouro": "Av. Paulista", "numero": "1000", "complemento": "Apto 12", "cep": "01310-100", "uf": "SP" },
    "rendaAnual": 150000
  }'

# Buscar (CPF com ou sem máscara)
curl http://localhost:8080/api/clientes/52998224725

# Listar todos
curl http://localhost:8080/api/clientes

# Listar com filtros e por página
curl "http://localhost:8080/api/clientes?classificacao=BOM&uf=SP&tamanho=10"

# Atualizar → score recalculado
curl -X PUT http://localhost:8080/api/clientes/52998224725 \
  -H "Content-Type: application/json" \
  -d '{
    "nome": "Maria Silva", "email": "maria@exemplo.com", "dataNascimento": "2003-03-20",
    "telefone": { "ddd": "11", "numero": "987654321" },
    "endereco": { "logradouro": "Av. Paulista", "numero": "1000", "cep": "01310100", "uf": "SP" },
    "rendaAnual": 60000
  }'

# Excluir → 204, apaga o cliente e seus dados pessoais
curl -i -X DELETE http://localhost:8080/api/clientes/52998224725
```

---

## Testes e cobertura

Os testes de integração sobem um PostgreSQL descartável via [Testcontainers](https://dotnet.testcontainers.org/), então **o Docker precisa estar rodando**. Os testes unitários e os de arquitetura não precisam dele.

```bash
# Todos os testes
dotnet test

# Sem Docker: unitários e arquitetura
dotnet test tests/ClienteScore.UnitTests
dotnet test tests/ClienteScore.ArchitectureTests
```

### Relatório de cobertura

A cobertura é medida pelo **coverlet** e o relatório é gerado pelo **ReportGenerator**, que já está no manifesto de ferramentas local (`dotnet-tools.json`):

```bash
dotnet tool restore
dotnet test --settings coverage.runsettings --collect "XPlat Code Coverage" --results-directory ./coverage/raw
dotnet tool run reportgenerator -reports:"coverage/raw/**/coverage.cobertura.xml" -targetdir:coverage/report -reporttypes:"Html;TextSummary"
```

O relatório HTML sai em `coverage/report/index.html` e o resumo em `coverage/report/Summary.txt`. A medição considera só o código de produção (os 4 projetos em `src/`).

| Projeto | Linhas |
|---|---|
| ClienteScore.Domain | 99,2% |
| ClienteScore.Application | 100% |
| ClienteScore.Infrastructure | 100% |
| ClienteScore.Api | 99,4% |
| **Total** | **99,6%** (branches: 98,6%) |

### CI

O workflow [`ci.yml`](.github/workflows/ci.yml) (GitHub Actions) roda a cada push e pull request, ou à mão pela aba **Actions**:

- **Build, testes e cobertura**: compila (avisos são erros), confere a formatação, roda os testes unitários, de arquitetura e de integração em passos separados e falha se a cobertura de linhas ficar abaixo de **80%**.
- **Docker Compose de ponta a ponta**: sobe a API e o banco como neste README, cadastra um cliente e confere o score.

A página de cada execução mostra o total de testes e a cobertura por classe. O relatório HTML completo fica em **Artifacts**, como `relatorio-de-cobertura`.

### O que é testado

- **Unitários** (`tests/ClienteScore.UnitTests`): algoritmo do CPF, cada validação, cálculo de idade (inclusive 29/02), **os limites exatos de cada faixa do score** (59.999,99 / 60.000 / 120.000 / 120.000,01; 24 / 25 / 40 / 41 anos), as notas de corte da classificação (249/250/399/400), as 9 combinações de faixa renda × idade, os casos de uso com repositório em memória e o score que muda no aniversário sem ninguém alterar o cadastro.
- **Integração** (`tests/ClienteScore.IntegrationTests`): a API inteira em memória (`WebApplicationFactory`) contra um PostgreSQL real. Cobre os status HTTP, o formato dos erros, a persistência de verdade do PUT, **10 POSTs simultâneos com o mesmo CPF (exatamente 1 é aceito)**, as constraints do banco, os status documentados no OpenAPI, migrações (idempotentes, com réplicas subindo juntas e sobre um banco que já tem dados), o health check com o banco fora do ar, se um erro 500 vaza detalhes internos, **a idempotência com 10 requisições simultâneas**, a paginação com filtros e a proteção de dados (trilha completa e sem dados pessoais, exclusão definitiva, logs mascarados).
- **Garantias de performance** (`PerformanceTests`, na integração): cada rota faz só os comandos SQL esperados (o PUT, por exemplo, faz um), e a busca, a atualização, a exclusão e a paginação conseguem usar os índices certos, sem ordenação extra. Não medem tempo, então não falham porque a máquina está ocupada.
- **Arquitetura** (`tests/ClienteScore.ArchitectureTests`): **toda regra de score criada está registrada**, nenhum ORM ou query builder entrou no projeto (nem como dependência indireta), o domínio não depende de nenhum pacote e a API não acessa o repositório diretamente.

### Teste de carga

Fica fora do `dotnet test`, porque o resultado depende da máquina. Usa o [k6](https://k6.io/) via Docker, com API e banco próprios, sem tocar nos seus dados:

```bash
docker compose -f tests/carga/docker-compose.yml up --build --attach k6 --exit-code-from k6
docker compose -f tests/carga/docker-compose.yml down -v
```

Leva cerca de 1 minuto: cadastra 5 mil clientes e exercita cada operação por 10 s com 20 usuários simultâneos. Falha se alguma resposta vier errada ou se o p99 passar do limite: 50 ms na busca e na página, 200 ms na página filtrada por classificação e 100 ms nas escritas. Dá para mudar a carga com as variáveis de ambiente `VUS` e `DURACAO` (em segundos).

---

## Contrato da API

Base: `/api/clientes`. JSON em camelCase. Datas em ISO 8601 (`yyyy-MM-dd`).

| Método | Rota | Sucesso | Erros |
|---|---|---|---|
| `POST` | `/api/clientes` | **201** + `Location` | 400, 409, 415, 422 |
| `GET` | `/api/clientes/{cpf}` | **200** | 400 (CPF inválido), 404 |
| `GET` | `/api/clientes` | **200** (array ordenado por nome) | 400 (parâmetro inválido) |
| `PUT` | `/api/clientes/{cpf}` | **200** | 400, 404, 415 |
| `DELETE` | `/api/clientes/{cpf}` | **204** | 400, 404 |

### Listagem: filtros e páginas

Sem parâmetros, a API devolve **todos** os clientes. Os filtros e a paginação são opcionais:

| Parâmetro | Valores |
|---|---|
| `classificacao` | `BOM`, `REGULAR` ou `MAU` |
| `uf` | Sigla de uma UF |
| `tamanho` | 1 a 100. Informar este parâmetro liga a paginação |
| `depoisDe` | Cursor da próxima página. Não monte à mão: use o `Link` |

```bash
curl -i "http://localhost:8080/api/clientes?classificacao=BOM&tamanho=50"
# Link: </api/clientes?tamanho=50&classificacao=BOM&depoisDe=MTIz...>; rel="next"
```

Para ler tudo por página, siga o cabeçalho `Link` até ele não vir mais. **Com uma base grande, prefira paginar**: a lista completa é montada inteira em memória.

**O filtro por classificação é feito na aplicação**, porque o score não é gravado. Ao paginar, a API lê o banco em lotes de 500 até encher a página, no máximo cerca de 5.000 clientes por requisição, para o tempo de resposta não depender do tamanho da base. Por isso uma página filtrada pode vir incompleta, ou até vazia, e ainda ter `Link`.

### Idempotência no cadastro

Se a conexão cair depois do `POST`, quem chamou não sabe se o cliente foi cadastrado. Com o cabeçalho opcional `Idempotency-Key` (1 a 255 caracteres, por exemplo um UUID), basta repetir a requisição:

| Repetição | Resposta |
|---|---|
| Mesma chave, mesmos dados | **201** igual ao original, com `Idempotency-Replayed: true` |
| Mesma chave, outros dados | **422** |
| Sem chave ou com chave nova | **409**, porque o CPF já existe |

A chave é gravada no mesmo comando que cadastra o cliente, então requisições simultâneas também funcionam. Junto dela fica só um hash dos dados enviados, para reconhecer a repetição; a resposta não é guardada. Uma tentativa que falhou não gasta a chave.

### Cliente (resposta)

```json
{
  "cpf": "52998224725",
  "nome": "Maria Silva",
  "email": "maria@exemplo.com",
  "dataNascimento": "1985-03-20",
  "telefone": { "ddd": "11", "numero": "987654321" },
  "endereco": {
    "logradouro": "Av. Paulista",
    "numero": "1000",
    "complemento": "Apto 12",
    "cep": "01310100",
    "uf": "SP"
  },
  "rendaAnual": 150000.00,
  "score": {
    "valor": 500,
    "classificacao": "BOM",
    "composicao": [
      { "regra": "rendaAnual", "pontos": 300 },
      { "regra": "idade", "pontos": 200 }
    ]
  }
}
```

A `composicao` mostra quanto cada regra contribuiu. Para um motor de crédito, um score sem explicação é difícil de auditar e de contestar, e isso também facilita depurar regras novas.

O **POST** recebe esse mesmo formato sem o `score`. O **PUT** recebe o mesmo formato sem o `cpf` e substitui todos os dados (semântica de PUT, não PATCH).

### Erros

Todos os erros seguem **Problem Details (RFC 9457)**, com `Content-Type: application/problem+json` e um `traceId` para correlacionar com os logs.

| Status | Quando |
|---|---|
| **400** | Validação de negócio (com `errors` por campo), JSON malformado, tipo errado, campo desconhecido, corpo ausente, CPF inválido na rota, paginação inválida |
| **404** | CPF válido, mas não cadastrado |
| **409** | CPF já cadastrado |
| **415** | Corpo enviado sem `Content-Type: application/json` |
| **422** | `Idempotency-Key` já usada com outros dados |
| **500** | Erro inesperado. Detalhes ficam só no log, nunca na resposta |

Validação devolve **todos** os erros de uma vez, com chaves no mesmo caminho do JSON:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Dados inválidos.",
  "status": 400,
  "detail": "Um ou mais campos são inválidos.",
  "errors": {
    "cpf": ["O CPF é inválido."],
    "dataNascimento": ["A data de nascimento não pode estar no futuro."],
    "endereco.uf": ["A UF deve ter 2 caracteres."],
    "rendaAnual": ["A renda anual não pode ser negativa."]
  },
  "traceId": "0HNQT43DGVIM7:00000001"
}
```

Usei **400** para validação, e não 422 (reservado para a chave de idempotência reutilizada, como recomenda o rascunho do IETF), para que todo erro de entrada do cliente tenha um único status. Quem integra trata o 400 e lê o corpo, que já diz o que corrigir.

---

## Arquitetura

Clean Architecture enxuta, em 4 projetos. As dependências apontam só para dentro:

```
Api ──► Infrastructure ──► Application ──► Domain
```

| Projeto | Responsabilidade | Depende de |
|---|---|---|
| **Domain** | `Cliente` e objetos de valor (`Cpf`, `Telefone`, `Endereco`), validações, **motor de score** (regras, calculadora, classificador). C# puro, sem nenhum pacote. | nada |
| **Application** | Casos de uso (`ClienteService`), contratos de entrada/saída, portas (`IClienteRepository`, `IAuditoriaDeAcesso`, `IRelogio`), registro das regras de score. | Domain |
| **Infrastructure** | Repositório com Npgsql + SQL, auditoria, migrações, relógio no fuso de negócio. | Application |
| **Api** | Minimal APIs, tradução de erros → HTTP, logs mascarados, OpenAPI, health check, composição da aplicação. | Infrastructure |

### Por que assim

- **O score é o coração do sistema e vai crescer** Ele fica no domínio, isolado de HTTP e banco, testável com `new` e sem mocks.
- **Regras como estratégias (`IRegraDeScore`)**: cada regra é uma classe pequena com uma única responsabilidade. A calculadora soma todas as regras registradas e não muda quando entra uma regra nova (aberto/fechado).
- **Domínio que se valida sozinho**: `Cliente.Criar` é o único jeito de obter um cliente novo e garante as invariantes. Não existe `Cliente` inválido em memória.
- **Erros de negócio são valores (`Result`), falhas inesperadas são exceções**: validação, cliente não encontrado e CPF duplicado voltam como `Result.Failure(erro)`, visíveis na assinatura dos métodos. `ResultHttpExtensions` é o único lugar que os converte em status HTTP. Banco fora do ar, bug e JSON malformado (que o próprio ASP.NET lança) continuam como exceção e passam pelo `TratadorDeExcecoes`.
- **Minimal APIs em vez de controllers**: são 5 rotas. A classe `ClientesEndpoints` deixa o contrato inteiro visível em uma tela.
- **`IRelogio`**: idade e "data no futuro" dependem de "hoje". Abstrair o relógio deixa os testes determinísticos e permite fixar o fuso de negócio.

### Decisão importante: o score não é persistido

O score é **calculado a cada leitura**. Ele depende da idade, que muda com o tempo sem ninguém tocar no cadastro, e das regras, que vão mudar. Um score gravado ficaria desatualizado no aniversário do cliente ou no deploy de uma regra nova. Calcular custa microssegundos por cliente.

---

## Como adicionar uma regra de score

1. Crie a regra em `src/ClienteScore.Domain/Scoring/Regras/`:

   ```csharp
   public sealed class RegraUf : IRegraDeScore
   {
       public string Nome => "uf";

       public int Pontuar(ContextoScore contexto) =>
           contexto.Cliente.Endereco.Uf == "SP" ? 50 : 0;
   }
   ```

2. Registre-a em `src/ClienteScore.Application/DependencyInjection.cs`:

   ```csharp
   services.AddSingleton<IRegraDeScore, RegraUf>();
   ```

3. Escreva os testes de limite em `tests/ClienteScore.UnitTests/Dominio/ScoreTests.cs`. Os testes que conferem o score total (em `ClienteServiceTests`, `ClientesApiTests` e `ListagemTests`) vão falhar se a regra pontuar os clientes que eles usam: é a mudança de comportamento aparecendo, e os valores esperados precisam ser atualizados.

Pronto: a regra entra na soma e aparece na `composicao` da resposta. Se uma regra precisar de algo que não está no cliente (ex.: data de referência, dados externos), o lugar é `ContextoScore`. As notas de corte da classificação ficam em `ClassificadorPadrao`.

---

## Banco de dados

**PostgreSQL 17**, acessado pelo **Npgsql** (driver ADO.NET nativo), com todo o SQL escrito à mão na pasta `Persistencia` (as consultas de cliente ficam em `ClienteRepository`). Nenhum ORM, micro-ORM ou query builder.

### Por que PostgreSQL

- Dado claramente relacional e com esquema fixo. As constraints (`UNIQUE`, `CHECK`) fazem o banco ser a última linha de defesa.
- **Unicidade do CPF garantida pelo banco**, não só pela aplicação: um "SELECT, depois INSERT" tem condição de corrida. Aqui o INSERT tenta e a violação `23505` vira `409`. Um teste dispara 10 cadastros simultâneos do mesmo CPF e confirma que só 1 entra.
- `bigint[]` com índice GIN responde "quem acessou este cliente?" sem uma linha de auditoria por cliente listado.
- Maduro, gratuito, com imagem Docker oficial leve.

### Modelagem

Uma tabela `clientes` e duas de apoio (`chaves_idempotencia` e `auditoria_acessos`). Telefone e endereço são **colunas prefixadas** (`telefone_ddd`, `endereco_uf`…) e não tabelas próprias: a relação é 1:1, nada é compartilhado, e tabelas separadas só trariam joins. No código eles continuam sendo objetos de valor (`Telefone`, `Endereco`).

- `id bigint identity` como chave primária técnica, `cpf` com `UNIQUE`. A chave técnica é estável e deixa a trilha de auditoria sem dados pessoais.
- CPF, CEP e telefone são guardados **só com dígitos**. A máscara é apresentação.
- `numeric(15,2)` para dinheiro, nunca ponto flutuante.
- `CHECK` para renda não negativa e formato de CPF, UF e CEP.
- `criado_em` / `atualizado_em` para auditoria básica.

### Performance das consultas

- **Busca, atualização e exclusão por CPF** usam o índice que a constraint `UNIQUE` já cria.
- **PUT com uma única ida ao banco**: ele substitui todos os dados, então não precisa ler o cliente antes. Um `UPDATE` que não altera nenhuma linha significa CPF não cadastrado (`404`).
- **Listagem**: os índices `(nome, id)` e `(endereco_uf, nome, id)` cobrem exatamente o filtro e o `ORDER BY nome, id`, então o banco não precisa ordenar. A coluna `nome` usa a ordenação `pt-BR-x-icu`; a padrão da imagem compara bytes e poria "Álvaro" depois de "Zeca".
- **Paginação por cursor, não por `OFFSET`**: `WHERE (nome, id) > (@nome, @id)` vai direto ao ponto no índice. Com `OFFSET`, o banco lê e descarta todas as linhas anteriores, e cada página fica mais lenta que a outra.
- **Auditoria sem viagem extra**: o registro do acesso vai no mesmo comando SQL (CTE). Só a listagem faz um segundo comando, depois de saber quais clientes devolveu.
- **`Max Auto Prepare=20`** na connection string: o Npgsql prepara sozinho os comandos mais usados, e o banco não reanalisa o mesmo SQL a cada chamada. Com um PgBouncer em modo transação, confira antes se ele está configurado para prepared statements.

### Migrações

Scripts SQL versionados em `src/ClienteScore.Infrastructure/Persistencia/Migracoes/V###__descricao.sql`, embutidos no assembly e aplicados quando a API sobe por um migrador de ~90 linhas (`MigradorDeBanco`):

- tabela `schema_migrations` registra o que já rodou (idempotente);
- cada script roda na sua própria transação;
- `pg_advisory_lock` impede duas réplicas de migrarem ao mesmo tempo.

Para mudar o esquema, crie `V006__....sql`. Dá para desligar a migração automática com `Banco__MigrarAoIniciar=false` (ex.: se a migração virar um passo do pipeline).

---

## Proteção de dados pessoais (LGPD)

| O quê | Como |
|---|---|
| **Trilha de auditoria** | Todo cadastro, consulta, listagem, alteração e exclusão grava quando, qual operação, quais clientes, quem, de qual IP e o `trace_id`. Se a auditoria falhar, o acesso também falha. |
| **Direito à eliminação** | `DELETE` apaga de verdade a linha e as chaves de idempotência. A trilha fica, só com o `id` interno, que não leva mais a ninguém: na prática, anônima. |
| **Logs** | CPF e e-mail são mascarados na saída, inclusive em mensagens do ASP.NET e em exceções (`***.***.***-25`). |

Quem acessou um cliente:

```sql
SELECT ocorrido_em, operacao, ator, origem, trace_id
FROM auditoria_acessos
WHERE cliente_ids @> ARRAY[1]::bigint[]
ORDER BY ocorrido_em;
```

**Limites que assumi:**

- **O `ator` é sempre `anonimo`** enquanto a API não tiver autenticação. A trilha já lê o usuário autenticado quando ele existir.
- Os dados ficam em texto claro no banco. Cifrar CPF, renda e nascimento na aplicação tiraria do banco as constraints, os índices e os filtros nesses campos e deixaria cada leitura mais cara. Em produção, eu usaria criptografia de disco e acesso restrito ao banco.
- O CPF vai na URL, como o enunciado define, e o cursor da listagem contém o nome do último cliente da página (em Base64, que não é proteção). Um proxy na frente da API precisa mascarar as URLs nos seus logs.
- Backups antigos continuam com os dados do cliente excluído até expirarem.
- Uma empresa de crédito pode ter obrigação legal de reter dados. Nesse caso, o `DELETE` precisaria de uma regra de retenção, que é decisão do negócio.

---

## Casos não especificados e como tratei

| Situação | Decisão |
|---|---|
| **Formato do CPF** | Aceito com ou sem máscara (`529.982.247-25` ou `52998224725`), na rota e no corpo. Armazenado e devolvido só com dígitos. |
| **CPFs com dígitos repetidos** (`111.111.111-11`) | Rejeitados. Passam no cálculo dos dígitos verificadores, mas não são emitidos pela Receita. |
| **CPF inválido na rota** (GET/PUT/DELETE) | `400`, não `404`. "Não existe" e "você mandou algo errado" são respostas diferentes. |
| **Alterar o CPF** | Não é permitido: o CPF é a identidade do cliente. O corpo do PUT não tem `cpf`, e mandá-lo dá `400`. |
| **Campos desconhecidos no JSON** | `400`. Pega erro de digitação do cliente (ex.: `rendaAnuall`) em vez de ignorar o campo e gravar outra coisa. |
| **Tipos frouxos** (`"rendaAnual": "85000"`) | `400`. Número tem que ser número. |
| **Campos obrigatórios** | Todos, exceto `endereco.complemento`. |
| **UF** | Além de ter 2 caracteres (regra do enunciado), precisa ser uma das 27 UFs reais. Aceita minúscula e normaliza (`sp` → `SP`). |
| **Idade** | Anos completos: com 40 anos e 11 meses a pessoa ainda tem 40 (→ +150). Quem nasceu em 29/02 completa ano em 01/03 nos anos não bissextos (Código Civil, art. 132, §3º). |
| **"Hoje"** | Calculado no fuso **America/Sao_Paulo**, não no do servidor (que em container costuma ser UTC). Senão, entre 21h e 0h a API já estaria "no dia seguinte" e erraria a idade de um aniversariante. O fuso é configurável (`FusoHorarioDeNegocio`). |
| **Nascimento hoje** | Válido (não é futuro). Idade 0. |
| **Nascimento muito antigo** | No máximo 130 anos atrás. Pega erro de digitação (ex.: `0190` em vez de `1990`), que daria a pontuação máxima de idade. |
| **Renda anual** | ≥ 0, no máximo 2 casas decimais, até 9.999.999.999.999,99 (limite do `numeric(15,2)`). Renda 0 é válida (+100). Sempre devolvida com 2 casas. |
| **E-mail** | Validado (formato simples, domínio com ponto). **Não** é único: o enunciado não pede, e famílias às vezes compartilham e-mail. |
| **Telefone** | DDD com 2 dígitos sem zero (11–99), número com 8 (fixo) ou 9 (celular) dígitos. Aceita máscara. |
| **CEP** | 8 dígitos, aceita `01310-100`. |
| **Tamanho de textos** | Limites alinhados com as colunas (nome 150, e-mail 254, logradouro 200…), com erro de validação claro em vez de erro de banco. |
| **Caracteres invisíveis** | Caracteres de controle (ex.: `\u0000`, quebra de linha) dão `400`. Texto só com caracteres invisíveis conta como vazio. |
| **Listagem** | Traz todos por padrão; a paginação é opcional (`tamanho`). Ordenada por nome como em português (`Álvaro, ana maria, Bruno`), sem depender do idioma do servidor. |
| **Exclusão** | Definitiva. Repetir o `DELETE` dá `404`, e o CPF pode ser cadastrado de novo. |
| **Atualização concorrente** | O último PUT vence. |
| **PUT inválido para CPF não cadastrado** | `400`: os dados são validados antes de ir ao banco. O `404` só aparece quando os dados são válidos. |

---

## Trade-offs

- **Listar todos × paginação obrigatória**: o enunciado pede todos, então cortar a lista por padrão seria surpresa para quem chama. O custo é uma resposta que cresce com a base. Em produção, com muitos clientes, eu tornaria a paginação obrigatória.

- **Result pattern × exceções** para erros de negócio: usei um `Result` próprio e pequeno, sem biblioteca. São desfechos esperados, e assim quem lê o método vê que ele pode falhar. O custo é mais código (o C# não propaga o erro sozinho, então cada etapa tem seu `if (x.IsFailure)`) e o risco de alguém ignorar o retorno. Para reduzir esse risco, acessar `Value` de uma falha lança exceção em vez de devolver nulo.
- **Testes de integração com Testcontainers × banco em memória**: são mais lentos e exigem Docker, mas testam o SQL, as constraints e a concorrência de verdade. Um fake em memória não pegaria um erro de SQL nem a corrida do CPF duplicado. A lógica pura continua com testes unitários rápidos, sem Docker.
- **Score calculado na leitura × persistido**: sempre correto, sem job de recálculo. O custo é filtrar por classificação na aplicação e não dar para ordenar por score.
- **Dados em texto claro × criptografia na aplicação**: preferi manter constraints, índices e consultas simples. O custo é depender da proteção do próprio banco (ver [Proteção de dados pessoais](#proteção-de-dados-pessoais-lgpd)).
- **4 projetos × projeto único**: para 4 endpoints, um projeto só funcionaria. Separei porque o enunciado avisa que o domínio vai crescer, e a separação faz o compilador impedir que o domínio dependa de banco ou HTTP.

---

## O que eu faria com mais tempo

- **Histórico de score**: gravar um snapshot do score e da versão das regras a cada cálculo relevante. Em crédito, é comum precisar responder "por que esse cliente era MAU no mês passado?".
- **Versionamento das regras** e regras configuráveis (faixas e pontos vindos de configuração ou banco) para mudar pesos sem deploy, se o negócio pedir.
- **Autenticação/autorização** (JWT/OAuth2), que também daria nome ao `ator` da auditoria.
- **Retenção**: apagar chaves de idempotência antigas e registros de auditoria vencidos.
- **Observabilidade**: OpenTelemetry (traces, métricas, logs estruturados) e métricas de negócio, como a distribuição de classificações.
- **Concorrência otimista no PUT** com `ETag`/`If-Match`, para não perder atualização silenciosamente.
- **Segurança no CI**: scan de vulnerabilidades das dependências e da imagem Docker.

---

## Estrutura

```
├── src/
│   ├── ClienteScore.Domain/          # entidades, validações, motor de score
│   │   ├── Comum/                    # Result, erros de negócio
│   │   ├── Clientes/                 # Cliente, Cpf, Telefone, Endereco
│   │   └── Scoring/                  # IRegraDeScore, CalculadoraDeScore, ClassificadorPadrao
│   │       └── Regras/               # RegraRendaAnual, RegraIdade  ← regras novas entram aqui
│   ├── ClienteScore.Application/     # ClienteService, contratos, portas, registro das regras
│   ├── ClienteScore.Infrastructure/  # ClienteRepository (Npgsql + SQL), auditoria, migrações
│   └── ClienteScore.Api/             # endpoints, tratamento de erros, logs mascarados, Program.cs
├── tests/
│   ├── ClienteScore.UnitTests/
│   ├── ClienteScore.ArchitectureTests/
│   ├── ClienteScore.IntegrationTests/
│   └── carga/                        # teste de carga (k6)
├── .github/workflows/ci.yml           # build, testes e cobertura mínima
├── docker-compose.yml, Dockerfile
├── coverage.runsettings, dotnet-tools.json
└── requests.http
```
