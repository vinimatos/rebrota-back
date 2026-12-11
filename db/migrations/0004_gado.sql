-- Meu gado: os lotes da fazenda e onde cada um está. Gravado só pelo .NET.
-- Nada é apagado: mudar o lote de área fecha o registro de onde ele estava e abre outro, para a
-- linha do tempo contar a história. Dados do produtor: só ele e o suporte do app veem (regra na aplicação).

-- ------------------------------------------------------------------ lote
CREATE TABLE lote (
  id             uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
  fazenda_id     uuid        NOT NULL REFERENCES fazenda (id) ON DELETE RESTRICT,
  nome           text        NOT NULL CHECK (length(btrim(nome)) BETWEEN 1 AND 60),
  categoria      text        NOT NULL CHECK (categoria IN ('bezerro', 'garrote', 'novilha', 'vaca', 'boi', 'touro', 'outro')),
  quantidade     integer     NOT NULL CHECK (quantidade BETWEEN 1 AND 100000),
  -- Peso médio informado no cadastro (opcional). As pesagens ficam na tabela pesagem.
  peso_medio_kg  numeric(6, 1) CHECK (peso_medio_kg IS NULL OR peso_medio_kg BETWEEN 1 AND 2000),
  data_peso      date,
  ativo          boolean     NOT NULL DEFAULT true,
  criado_em      timestamptz NOT NULL DEFAULT now(),
  CHECK ((peso_medio_kg IS NULL) = (data_peso IS NULL))
);
CREATE INDEX ix_lote_fazenda ON lote (fazenda_id);
CREATE UNIQUE INDEX ux_lote_nome ON lote (fazenda_id, lower(btrim(nome))) WHERE ativo;

-- ------------------------------------------------------------------ lote_local
-- Onde o lote esteve: [desde, ate). ate nulo = onde está agora. area_id nulo = "não sei".
CREATE TABLE lote_local (
  id         bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  lote_id    uuid        NOT NULL REFERENCES lote (id) ON DELETE RESTRICT,
  area_id    uuid        REFERENCES area (id) ON DELETE RESTRICT,
  desde      date        NOT NULL,
  ate        date,
  criado_em  timestamptz NOT NULL DEFAULT now(),
  CHECK (ate IS NULL OR ate >= desde)
);
-- Um lugar aberto por lote
CREATE UNIQUE INDEX ux_lote_local_aberto ON lote_local (lote_id) WHERE ate IS NULL;
CREATE INDEX ix_lote_local_lote ON lote_local (lote_id, desde DESC, id DESC);
CREATE INDEX ix_lote_local_area ON lote_local (area_id) WHERE ate IS NULL;

-- A área tem de ser da mesma fazenda do lote
CREATE FUNCTION lote_local_conferir_area() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NEW.area_id IS NOT NULL AND NOT EXISTS (
    SELECT 1 FROM lote l JOIN area a ON a.fazenda_id = l.fazenda_id WHERE l.id = NEW.lote_id AND a.id = NEW.area_id
  ) THEN
    RAISE EXCEPTION 'A área % não é da fazenda do lote %', NEW.area_id, NEW.lote_id;
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_lote_local_area BEFORE INSERT ON lote_local
  FOR EACH ROW EXECUTE FUNCTION lote_local_conferir_area();

-- Histórico não se edita nem se apaga: a única mudança aceita é fechar o registro aberto (ate)
CREATE FUNCTION lote_local_so_fechar() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'DELETE' THEN
    RAISE EXCEPTION 'O histórico de onde o lote esteve não pode ser apagado';
  END IF;
  IF OLD.ate IS NOT NULL OR NEW.ate IS NULL
     OR NEW.lote_id <> OLD.lote_id OR NEW.area_id IS DISTINCT FROM OLD.area_id OR NEW.desde <> OLD.desde THEN
    RAISE EXCEPTION 'O histórico de onde o lote esteve só pode ser fechado, nunca editado';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_lote_local_historico BEFORE UPDATE OR DELETE ON lote_local
  FOR EACH ROW EXECUTE FUNCTION lote_local_so_fechar();
