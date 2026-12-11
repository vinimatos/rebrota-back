-- Lista de documentos do crédito rural: o que o produtor já tem ("Já tenho") e o que não serve para ele ("Não preciso",
-- só nos documentos que valem em um caso, como a certidão de casamento ou o contrato de arrendamento). A lista dos
-- documentos fica no arquivo de frases (credito.documentos); aqui só a chave, conferida pela aplicação.
-- É preferência da fazenda, não lançamento: desfazer apaga a linha. marcado_em é o dia na Bahia (Relogio.Hoje), para
-- lembrar de conferir a validade do que foi marcado há mais de um ano.
--
-- Para desfazer: DROP TABLE credito_documento;

CREATE TABLE credito_documento (
  fazenda_id  uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  documento   text        NOT NULL CHECK (documento ~ '^[a-z][a-zA-Z]{1,39}$'),
  situacao    text        NOT NULL CHECK (situacao IN ('tenho', 'nao_preciso')),
  marcado_em  date        NOT NULL,
  usuario_id  uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em   timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (fazenda_id, documento)
);
