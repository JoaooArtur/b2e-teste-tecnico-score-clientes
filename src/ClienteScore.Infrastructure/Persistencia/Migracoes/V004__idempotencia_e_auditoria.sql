CREATE TABLE chaves_idempotencia (
    chave      varchar(255) PRIMARY KEY,
    impressao  bytea        NOT NULL,
    cliente_id bigint       NOT NULL REFERENCES clientes (id) ON DELETE CASCADE,
    criada_em  timestamptz  NOT NULL DEFAULT now()
);

CREATE INDEX ix_chaves_idempotencia_cliente ON chaves_idempotencia (cliente_id);

-- cliente_ids não é chave estrangeira de propósito: a trilha sobrevive à exclusão do cliente, sem dados pessoais dele.
CREATE TABLE auditoria_acessos (
    id          bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    ocorrido_em timestamptz NOT NULL DEFAULT now(),
    operacao    text        NOT NULL,
    cliente_ids bigint[]    NOT NULL,
    ator        text        NOT NULL,
    origem      text        NULL,
    trace_id    text        NULL,

    CONSTRAINT ck_auditoria_operacao CHECK (operacao IN ('CADASTRO', 'CONSULTA', 'LISTAGEM', 'ATUALIZACAO', 'EXCLUSAO'))
);

CREATE INDEX ix_auditoria_acessos_clientes ON auditoria_acessos USING gin (cliente_ids);
