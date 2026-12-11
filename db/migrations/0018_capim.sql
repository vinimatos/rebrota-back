-- Coleta no campo para, mais tarde, calibrar a capacidade do pasto (o app ainda não mostra "dias de pasto"):
-- a altura do capim em 3 níveis, com foto do mesmo ponto, quando o lote entra e a cada 15 dias; e, em poucos
-- pastos, o corte de 1 m² (o peso do capim cortado num quadrado de 1 metro por 1 metro).

-- ------------------------------------------------------------------ medida_capim
CREATE TABLE medida_capim (
  id          bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  area_id     uuid        NOT NULL REFERENCES area (id) ON DELETE CASCADE,
  data        date        NOT NULL,
  altura      text        NOT NULL CHECK (altura IN ('canela', 'joelho', 'cintura')),
  -- O lote que estava no pasto (contexto para a calibração; o lote apagado de vez some daqui)
  lote_id     uuid        REFERENCES lote (id) ON DELETE SET NULL,
  foto_tipo   text        CHECK (foto_tipo IN ('image/jpeg', 'image/png', 'image/webp', 'image/heic', 'image/heif')),
  foto        bytea       CHECK (octet_length(foto) BETWEEN 1 AND 8388608),
  usuario_id  uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em   timestamptz NOT NULL DEFAULT now(),
  CHECK ((foto IS NULL) = (foto_tipo IS NULL))
);
CREATE INDEX ix_medida_capim_area ON medida_capim (area_id, data DESC, id DESC);

-- ------------------------------------------------------------------ corte_capim
CREATE TABLE corte_capim (
  id          bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  area_id     uuid        NOT NULL REFERENCES area (id) ON DELETE CASCADE,
  data        date        NOT NULL,
  -- Peso do capim cortado rente ao chão no quadrado de 1 m², pesado na hora (verde)
  peso_kg     numeric(6, 3) NOT NULL CHECK (peso_kg > 0 AND peso_kg <= 20),
  observacao  text        CHECK (char_length(observacao) <= 300),
  foto_tipo   text        CHECK (foto_tipo IN ('image/jpeg', 'image/png', 'image/webp', 'image/heic', 'image/heif')),
  foto        bytea       CHECK (octet_length(foto) BETWEEN 1 AND 8388608),
  usuario_id  uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em   timestamptz NOT NULL DEFAULT now(),
  CHECK ((foto IS NULL) = (foto_tipo IS NULL))
);
CREATE INDEX ix_corte_capim_area ON corte_capim (area_id, data DESC, id DESC);
