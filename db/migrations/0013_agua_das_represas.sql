-- Água das represas: o espelho d'água medido pelo satélite em cada cena (script agua_represas.py), a
-- profundidade que o produtor informa (o satélite não vê a profundidade) e quais lotes bebem em cada
-- represa. Com isso o sistema estima até quando a água dura se não chover.

-- ------------------------------------------------------------------ profundidade
-- "Quando ela enche, quantos metros tem no meio?" (um chute do produtor serve). Só para represa.
ALTER TABLE area
  ADD COLUMN profundidade_m           numeric(4, 1),
  ADD COLUMN profundidade_informada_em timestamptz,
  ADD CONSTRAINT ck_area_profundidade CHECK (profundidade_m IS NULL OR (tipo = 'represa' AND profundidade_m BETWEEN 0.3 AND 30));

-- ------------------------------------------------------------------ leitura_agua (Python)
-- Uma por represa e cena. area_agua_m2 = pixels com água × 100 m² (pixel de 10 m). Válida só com 80%
-- da represa sem nuvem, como a leitura do pasto.
CREATE TABLE leitura_agua (
  area_id         uuid        NOT NULL REFERENCES area (id) ON DELETE CASCADE,
  imagem_id       bigint      NOT NULL REFERENCES imagem (id) ON DELETE CASCADE,
  pixels_represa  integer     NOT NULL CHECK (pixels_represa > 0),
  pixels_agua     integer     NOT NULL CHECK (pixels_agua >= 0 AND pixels_agua <= pixels_represa),
  area_agua_m2    numeric(12, 0) NOT NULL CHECK (area_agua_m2 >= 0),
  pct_limpa       double precision NOT NULL CHECK (pct_limpa BETWEEN 0 AND 100),
  valida          boolean     NOT NULL,
  criado_em       timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (area_id, imagem_id),
  CONSTRAINT ck_leitura_agua_valida CHECK (NOT valida OR pct_limpa >= 80)
);

-- Desenho trocado apaga também as leituras de água (a represa medida era outra)
CREATE OR REPLACE FUNCTION area_apagar_leituras() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  DELETE FROM leitura WHERE area_id = NEW.id;
  DELETE FROM faixa_normal WHERE area_id = NEW.id;
  DELETE FROM leitura_agua WHERE area_id = NEW.id;
  RETURN NULL;
END $$;

-- ------------------------------------------------------------------ lote → represa
-- Onde o lote bebe. Nulo: não informado (o lote não entra na conta de nenhuma represa).
ALTER TABLE lote ADD COLUMN represa_id uuid REFERENCES area (id) ON DELETE SET NULL;
CREATE INDEX ix_lote_represa ON lote (represa_id) WHERE represa_id IS NOT NULL;

-- A represa precisa ser da mesma fazenda do lote e do tipo represa
CREATE FUNCTION lote_conferir_represa() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NEW.represa_id IS NOT NULL AND NOT EXISTS (
       SELECT 1 FROM area a WHERE a.id = NEW.represa_id AND a.fazenda_id = NEW.fazenda_id AND a.tipo = 'represa') THEN
    RAISE EXCEPTION 'A represa % não é desta fazenda', NEW.represa_id USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_lote_represa BEFORE INSERT OR UPDATE OF represa_id ON lote
  FOR EACH ROW EXECUTE FUNCTION lote_conferir_represa();
