-- Divisão de área pelo produtor: ele marca no mapa a linha da cerca e a área vira duas. A original é
-- desativada (nunca apagada: leituras, retornos e o histórico dos lotes continuam ligados a ela), as duas
-- partes nascem ativas e os lotes que estavam na original passam para a parte escolhida.
-- As partes já aparecem no painel, mas o satélite só começa depois que o administrador aprova o desenho:
-- a aprovação libera a leitura e grava o pedido de processamento (histórico desde 2018).

-- ------------------------------------------------------------------ área: leitura liberada
-- Falsa enquanto o desenho feito pelo produtor espera a aprovação. O job processa só as áreas
-- "ativa AND leitura_liberada"; as áreas do KML já nascem liberadas.
ALTER TABLE area ADD COLUMN leitura_liberada boolean NOT NULL DEFAULT true;

-- ------------------------------------------------------------------ área: dentro da fazenda e sem sobreposição
-- Vale para as áreas de pasto, caatinga e piquete ativas (a represa pode ficar fora da fazenda, onde o gado
-- bebe, e fica por cima do pasto). Pasto e caatinga não se sobrepõem entre si; piquete não se sobrepõe a
-- outro piquete (ele pode ficar dentro de um pasto). Folga de 0,5% da área (mínimo 1 m²) para o traço feito à
-- mão no KML; as partes de uma divisão saem do corte exato e não chegam perto dela.
CREATE FUNCTION area_conferir_desenho() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
  folga double precision;
  fazenda_geom geometry;
  outra text;
BEGIN
  IF NOT NEW.ativa OR NEW.tipo = 'represa' THEN
    RETURN NEW;
  END IF;
  folga := greatest(1.0, ST_Area(NEW.geom::geography) * 0.005);

  SELECT geom INTO fazenda_geom FROM fazenda WHERE id = NEW.fazenda_id;
  IF fazenda_geom IS NOT NULL AND ST_Area(ST_Difference(NEW.geom, fazenda_geom)::geography) > folga THEN
    RAISE EXCEPTION 'A área "%" sai do desenho da fazenda.', NEW.nome USING ERRCODE = 'check_violation';
  END IF;

  SELECT a.nome INTO outra
  FROM area a
  WHERE a.fazenda_id = NEW.fazenda_id AND a.id <> NEW.id AND a.ativa
    AND (CASE WHEN a.tipo IN ('pasto', 'caatinga') THEN 'terra' WHEN a.tipo = 'piquete' THEN 'piquete' END)
      = (CASE WHEN NEW.tipo IN ('pasto', 'caatinga') THEN 'terra' ELSE 'piquete' END)
    AND ST_Intersects(a.geom, NEW.geom)
    AND ST_Area(ST_Intersection(a.geom, NEW.geom)::geography) > folga
  LIMIT 1;
  IF outra IS NOT NULL THEN
    RAISE EXCEPTION 'A área "%" fica por cima da área "%".', NEW.nome, outra USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_area_conferir_desenho BEFORE INSERT OR UPDATE OF geom, ativa, tipo, fazenda_id ON area
  FOR EACH ROW EXECUTE FUNCTION area_conferir_desenho();

-- ------------------------------------------------------------------ processamento: pedido da divisão
-- origem 'divisao': gravado quando o administrador aprova a divisão. historico_desde: a partir de quando o job
-- busca as fotos (nulo: só as novas). Se já houver um pedido na fila, a aprovação usa o mesmo (um por vez).
ALTER TABLE processamento DROP CONSTRAINT processamento_origem_check;
ALTER TABLE processamento ADD CONSTRAINT processamento_origem_check
  CHECK (origem IN ('agendado', 'manual', 'importacao', 'divisao'));
ALTER TABLE processamento ADD COLUMN historico_desde date;

-- ------------------------------------------------------------------ divisao_area
CREATE TABLE divisao_area (
  id                uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
  fazenda_id        uuid        NOT NULL REFERENCES fazenda (id) ON DELETE RESTRICT,
  -- Uma área se divide uma vez só (depois disso ela fica desativada)
  area_original_id  uuid        NOT NULL UNIQUE REFERENCES area (id) ON DELETE RESTRICT,
  area_a_id         uuid        NOT NULL UNIQUE REFERENCES area (id) ON DELETE RESTRICT,
  area_b_id         uuid        NOT NULL UNIQUE REFERENCES area (id) ON DELETE RESTRICT,
  -- A linha marcada no mapa, já com as pontas prolongadas
  linha             geometry(LineString, 4674) NOT NULL,
  data              date        NOT NULL,
  usuario_id        uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em         timestamptz NOT NULL DEFAULT now(),
  -- Aprovação: quem aprovou (nulo na aprovação automática), quando e o pedido de processamento
  aprovada_em       timestamptz,
  aprovada_por      uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  aprovacao_automatica boolean  NOT NULL DEFAULT false,
  processamento_id  bigint      REFERENCES processamento (id) ON DELETE RESTRICT,
  CHECK (area_original_id <> area_a_id AND area_original_id <> area_b_id AND area_a_id <> area_b_id),
  CHECK ((aprovada_em IS NULL) = (processamento_id IS NULL)),
  CHECK (aprovada_em IS NOT NULL OR (aprovada_por IS NULL AND NOT aprovacao_automatica)),
  CHECK (aprovada_por IS NULL OR NOT aprovacao_automatica)
);
CREATE INDEX ix_divisao_fazenda ON divisao_area (fazenda_id, data DESC);
CREATE INDEX ix_divisao_aguardando ON divisao_area (criado_em) WHERE aprovada_em IS NULL;

-- Registro de divisão não se edita nem se apaga; a única mudança aceita é a aprovação, uma vez
CREATE FUNCTION divisao_so_aprovar() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'DELETE' THEN
    RAISE EXCEPTION 'O registro da divisão não pode ser apagado';
  END IF;
  IF OLD.aprovada_em IS NOT NULL OR NEW.aprovada_em IS NULL
     OR NEW.fazenda_id <> OLD.fazenda_id OR NEW.area_original_id <> OLD.area_original_id
     OR NEW.area_a_id <> OLD.area_a_id OR NEW.area_b_id <> OLD.area_b_id
     OR NOT ST_Equals(NEW.linha, OLD.linha) OR NEW.data <> OLD.data OR NEW.usuario_id <> OLD.usuario_id THEN
    RAISE EXCEPTION 'O registro da divisão só pode ser aprovado, uma vez';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_divisao_historico BEFORE UPDATE OR DELETE ON divisao_area
  FOR EACH ROW EXECUTE FUNCTION divisao_so_aprovar();
