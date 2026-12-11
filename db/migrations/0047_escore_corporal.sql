-- Escore corporal (nota do corpo de 1 a 5, de meia em meia) por lote: olhando costelas, coluna e garupa, sem balança.
-- Lançado por engano sai com cancelado_em; o lote apagado de vez leva as notas junto (ON DELETE CASCADE).
CREATE TABLE escore_corporal (
  id             bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id     uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  lote_id        uuid        NOT NULL REFERENCES lote (id) ON DELETE CASCADE,
  data           date        NOT NULL,
  nota           numeric(2,1) NOT NULL CHECK (nota BETWEEN 1 AND 5 AND nota * 2 = floor(nota * 2)),
  -- Quantos animais foram olhados (opcional)
  animais        integer     CHECK (animais IS NULL OR animais >= 1),
  observacao     text        CHECK (observacao IS NULL OR length(observacao) <= 300),
  usuario_id     uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em      timestamptz NOT NULL DEFAULT now(),
  envio          uuid,
  cancelado_em   timestamptz,
  cancelado_por  uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  CHECK ((cancelado_em IS NULL) = (cancelado_por IS NULL))
);
CREATE INDEX ix_escore_lote ON escore_corporal (lote_id, data DESC, id DESC) WHERE cancelado_em IS NULL;
CREATE UNIQUE INDEX ux_escore_envio ON escore_corporal (lote_id, envio) WHERE envio IS NOT NULL;

-- O lote é da fazenda
CREATE FUNCTION escore_conferir_lote() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM lote l WHERE l.id = NEW.lote_id AND l.fazenda_id = NEW.fazenda_id) THEN
    RAISE EXCEPTION 'O lote % não é da fazenda %', NEW.lote_id, NEW.fazenda_id;
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_escore_lote BEFORE INSERT OR UPDATE OF lote_id, fazenda_id ON escore_corporal
  FOR EACH ROW EXECUTE FUNCTION escore_conferir_lote();
