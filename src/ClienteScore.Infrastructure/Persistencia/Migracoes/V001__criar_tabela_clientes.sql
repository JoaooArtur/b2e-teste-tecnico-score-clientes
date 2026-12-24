CREATE TABLE clientes (
    id                   bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    cpf                  char(11)      NOT NULL,
    nome                 varchar(150)  NOT NULL,
    email                varchar(254)  NOT NULL,
    data_nascimento      date          NOT NULL,
    telefone_ddd         char(2)       NOT NULL,
    telefone_numero      varchar(9)    NOT NULL,
    endereco_logradouro  varchar(200)  NOT NULL,
    endereco_numero      varchar(20)   NOT NULL,
    endereco_complemento varchar(100)  NULL,
    endereco_cep         char(8)       NOT NULL,
    endereco_uf          char(2)       NOT NULL,
    renda_anual          numeric(15,2) NOT NULL,
    criado_em            timestamptz   NOT NULL DEFAULT now(),
    atualizado_em        timestamptz   NOT NULL DEFAULT now(),

    CONSTRAINT uq_clientes_cpf UNIQUE (cpf),

    CONSTRAINT ck_clientes_cpf_digitos CHECK (cpf ~ '^[0-9]{11}$'),
    CONSTRAINT ck_clientes_renda_nao_negativa CHECK (renda_anual >= 0),
    CONSTRAINT ck_clientes_uf CHECK (endereco_uf ~ '^[A-Z]{2}$'),
    CONSTRAINT ck_clientes_cep CHECK (endereco_cep ~ '^[0-9]{8}$')
);

CREATE INDEX ix_clientes_nome ON clientes (nome);
