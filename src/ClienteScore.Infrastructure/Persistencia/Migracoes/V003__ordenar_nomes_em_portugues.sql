-- A ordenação padrão da imagem do banco compara bytes: "Álvaro" viria depois de "Zeca".
-- O ALTER também refaz o índice ix_clientes_nome_cpf com a nova ordenação.
ALTER TABLE clientes ALTER COLUMN nome TYPE varchar(150) COLLATE "pt-BR-x-icu";
