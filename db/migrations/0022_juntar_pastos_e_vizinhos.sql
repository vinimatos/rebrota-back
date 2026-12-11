-- "Tirar cerca": o produtor junta dois pastos vizinhos num só. As duas áreas são desativadas (nunca apagadas:
-- leituras, retornos e o histórico dos lotes continuam ligados a elas) e nasce a área nova, com o desenho das
-- duas juntas, feito pelo PostGIS. Os lotes das duas passam para a nova. Quando as duas são as partes de uma
-- divisão que vale hoje, tirar a cerca é desfazer essa divisão (a área original volta) e nada é gravado aqui.
-- A marcação é responsabilidade do produtor: a nova já sai com a leitura liberada e o pedido de processamento.
--
-- E a trava que faltava: uma fazenda não pode ficar por cima de outra já cadastrada. O limite do produtor é o
-- KML que o administrador envia; se o desenho de uma fazenda entra na do vizinho (também cliente), o envio do KML
-- é recusado com a mensagem para o administrador.

-- ------------------------------------------------------------------ juncao_area
CREATE TABLE juncao_area (
  id                uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
  fazenda_id        uuid        NOT NULL REFERENCES fazenda (id) ON DELETE RESTRICT,
  -- Uma área entra numa junção uma vez só (depois disso ela fica desativada)
  area_a_id         uuid        NOT NULL UNIQUE REFERENCES area (id) ON DELETE RESTRICT,
  area_b_id         uuid        NOT NULL UNIQUE REFERENCES area (id) ON DELETE RESTRICT,
  area_nova_id      uuid        NOT NULL UNIQUE REFERENCES area (id) ON DELETE RESTRICT,
  -- A cerca que saiu (a divisa entre as duas), para a área técnica conferir
  cerca             geometry(Geometry, 4674),
  data              date        NOT NULL,
  usuario_id        uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  -- Pedido de processamento do satélite da área nova (histórico desde 2018)
  processamento_id  bigint      REFERENCES processamento (id) ON DELETE RESTRICT,
  criado_em         timestamptz NOT NULL DEFAULT now(),
  CHECK (area_a_id <> area_b_id AND area_nova_id <> area_a_id AND area_nova_id <> area_b_id)
);
CREATE INDEX ix_juncao_fazenda ON juncao_area (fazenda_id, data DESC);

-- O registro da junção é histórico: não muda nem é apagado
CREATE FUNCTION juncao_historico() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  RAISE EXCEPTION 'O registro da junção de pastos não pode ser mudado nem apagado';
END $$;
CREATE TRIGGER tg_juncao_historico BEFORE UPDATE OR DELETE ON juncao_area
  FOR EACH ROW EXECUTE FUNCTION juncao_historico();

-- ------------------------------------------------------------------ fazenda: sem entrar na fazenda vizinha
-- Folga de 0,5% da área (mínimo 1 m²), como nas áreas: a cerca de divisa é traçada à mão nos dois KMLs e
-- sempre encosta um pouco.
CREATE FUNCTION fazenda_conferir_vizinhas() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
  folga double precision;
  outra text;
  invasao numeric;
BEGIN
  IF NEW.geom IS NULL THEN
    RETURN NEW;
  END IF;
  folga := greatest(1.0, ST_Area(NEW.geom::geography) * 0.005);
  SELECT f.nome, area_em_tarefas(ST_Intersection(f.geom, NEW.geom)) INTO outra, invasao
  FROM fazenda f
  WHERE f.id <> NEW.id AND f.geom IS NOT NULL
    AND ST_Intersects(f.geom, NEW.geom)
    AND ST_Area(ST_Intersection(f.geom, NEW.geom)::geography) > folga
  ORDER BY ST_Area(ST_Intersection(f.geom, NEW.geom)::geography) DESC
  LIMIT 1;
  IF outra IS NOT NULL THEN
    RAISE EXCEPTION 'O desenho da fazenda "%" entra % tarefas na fazenda "%", que já está cadastrada. Confira a divisa no KML.',
      NEW.nome, replace(round(invasao, 1)::text, '.', ','), outra USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_fazenda_conferir_vizinhas BEFORE INSERT OR UPDATE OF geom ON fazenda
  FOR EACH ROW EXECUTE FUNCTION fazenda_conferir_vizinhas();
