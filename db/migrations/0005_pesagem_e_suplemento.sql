-- Pesagem e o que o gado come. Gravado só pelo .NET; dados do produtor (só ele e o suporte veem).
-- Nada é sobrescrito: trocar de ração fecha o registro em uso e abre outro.

-- ------------------------------------------------------------------ pesagem
CREATE TABLE pesagem (
  id             bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  lote_id        uuid        NOT NULL REFERENCES lote (id) ON DELETE RESTRICT,
  data           date        NOT NULL,
  peso_medio_kg  numeric(6, 1) NOT NULL CHECK (peso_medio_kg BETWEEN 1 AND 2000),
  qtd_animais    integer     NOT NULL CHECK (qtd_animais BETWEEN 1 AND 100000),
  usuario_id     uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em      timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX ix_pesagem_lote ON pesagem (lote_id, data DESC, id DESC);

-- ------------------------------------------------------------------ suplemento
-- Em uso de [desde, ate). ate nulo = em uso. Um lote pode receber mais de um ao mesmo tempo (sal mineral
-- e proteinado, por exemplo).
CREATE TABLE suplemento (
  id                 bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  lote_id            uuid        NOT NULL REFERENCES lote (id) ON DELETE RESTRICT,
  tipo               text        NOT NULL CHECK (tipo IN ('sal_mineral', 'proteinado', 'proteico_energetico', 'racao', 'silagem', 'palma', 'outro')),
  nome               text        CHECK (nome IS NULL OR length(btrim(nome)) BETWEEN 1 AND 60),
  kg_dia_por_animal  numeric(7, 3) NOT NULL CHECK (kg_dia_por_animal > 0 AND kg_dia_por_animal <= 200),
  preco_kg           numeric(10, 2) CHECK (preco_kg IS NULL OR preco_kg >= 0),
  desde              date        NOT NULL,
  ate                date,
  criado_em          timestamptz NOT NULL DEFAULT now(),
  CHECK (ate IS NULL OR ate >= desde)
);
CREATE INDEX ix_suplemento_lote ON suplemento (lote_id, desde DESC, id DESC);

-- Registro de ração não se edita nem se apaga: a única mudança aceita é fechar o que está em uso (ate)
CREATE FUNCTION suplemento_so_fechar() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'DELETE' THEN
    RAISE EXCEPTION 'O registro do que o lote come não pode ser apagado';
  END IF;
  IF OLD.ate IS NOT NULL OR NEW.ate IS NULL
     OR NEW.lote_id <> OLD.lote_id OR NEW.tipo <> OLD.tipo OR NEW.nome IS DISTINCT FROM OLD.nome
     OR NEW.kg_dia_por_animal <> OLD.kg_dia_por_animal OR NEW.preco_kg IS DISTINCT FROM OLD.preco_kg OR NEW.desde <> OLD.desde THEN
    RAISE EXCEPTION 'O registro do que o lote come só pode ser encerrado, nunca editado';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_suplemento_historico BEFORE UPDATE OR DELETE ON suplemento
  FOR EACH ROW EXECUTE FUNCTION suplemento_so_fechar();
