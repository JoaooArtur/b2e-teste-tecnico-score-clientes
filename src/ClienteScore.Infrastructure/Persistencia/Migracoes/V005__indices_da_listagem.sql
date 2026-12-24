CREATE INDEX ix_clientes_nome_id ON clientes (nome, id);
CREATE INDEX ix_clientes_uf_nome_id ON clientes (endereco_uf, nome, id);

DROP INDEX ix_clientes_nome_cpf;
