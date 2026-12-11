-- Editar e remover o que o produtor lançou, sem apagar nada do banco.

-- ------------------------------------------------------------------ lote: alterações e encerramento
-- Cada edição do lote (nome, categoria, quantidade) fica registrada, para a linha do tempo.
CREATE TABLE lote_alteracao (
  id          bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  lote_id     uuid        NOT NULL REFERENCES lote (id) ON DELETE RESTRICT,
  campo       text        NOT NULL CHECK (campo IN ('nome', 'categoria', 'quantidade')),
  antes       text        NOT NULL,
  depois      text        NOT NULL,
  data        date        NOT NULL,
  usuario_id  uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em   timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX ix_lote_alteracao_lote ON lote_alteracao (lote_id, data, id);

-- Encerrar o lote (vendido, abatido...): sai da lista, o histórico fica. "engano" = cadastrado por engano.
ALTER TABLE lote ADD COLUMN encerrado_em date;
ALTER TABLE lote ADD COLUMN motivo_encerramento text
  CHECK (motivo_encerramento IS NULL OR motivo_encerramento IN ('vendido', 'abatido', 'morreram', 'transferido', 'engano'));
ALTER TABLE lote ADD CONSTRAINT ck_lote_encerrado
  CHECK (ativo = (encerrado_em IS NULL) AND (encerrado_em IS NULL) = (motivo_encerramento IS NULL));

-- ------------------------------------------------------------------ pesagem: anular a lançada por engano
-- A anulação é uma "correção" (corrige_id) marcada com anula: a pesagem original e a anulação saem das
-- contas, mas ficam guardadas.
ALTER TABLE pesagem ADD COLUMN anula boolean NOT NULL DEFAULT false;
ALTER TABLE pesagem ADD CONSTRAINT ck_pesagem_anula CHECK (NOT anula OR corrige_id IS NOT NULL);
