-- Represa que o satélite não vê. No sertão a represa fica coberta de plantas (rufo, baronesa) por meses: a foto mostra
-- verde onde há água, e a conta dizia que ela secou. Duas saídas, as duas guardadas em area (a represa continua sendo
-- uma área do tipo represa, para os lotes beberem nela e a autonomia contar com ela):
--
-- 1. Represa informada pelo produtor (informada): cadastrada na tela Água com o nome, o pasto onde fica e, se ele
--    souber, o tamanho de cheia (em tarefas, gravado em m²) e a profundidade. Não vai para o satélite (leitura_liberada
--    falso e o nome original "informada_<id>", que o script nunca usa). O desenho é só uma marca pequena no meio do
--    pasto, para ela aparecer no mapa dentro dele; o tamanho de verdade é o informado.
-- 2. Represa do satélite coberta de plantas (coberta_plantas): o produtor avisa, e a conta para de confiar na foto.
--
-- Nas duas, a água de hoje vem do produtor: nivel_represa guarda "como está a água" (de 0, vazia, a 100, cheia), como a
-- medição da cisterna (medicao_agua): não se edita nem se apaga, a mais recente vale e fica resumida em
-- area.nivel_pct/nivel_em. O envio (gerado no celular) faz o reenvio sem sinal não gravar duas vezes.
--
-- Para desfazer: DROP TABLE nivel_represa; DROP FUNCTION nivel_represa_conferir, nivel_represa_imutavel,
--                nivel_represa_resumir, area_conferir_pasto; ALTER TABLE area DROP COLUMN informada, pasto_id,
--                cheia_informada_m2, coberta_plantas, nivel_pct, nivel_em.

ALTER TABLE area
  ADD COLUMN informada          boolean       NOT NULL DEFAULT false,
  ADD COLUMN pasto_id           uuid          REFERENCES area (id) ON DELETE RESTRICT,
  ADD COLUMN cheia_informada_m2 numeric(12, 0),
  ADD COLUMN coberta_plantas    boolean       NOT NULL DEFAULT false,
  ADD COLUMN nivel_pct          smallint      CHECK (nivel_pct BETWEEN 0 AND 100),
  ADD COLUMN nivel_em           date,
  ADD CONSTRAINT ck_area_informada CHECK (NOT informada OR (tipo = 'represa' AND pasto_id IS NOT NULL AND NOT leitura_liberada)),
  ADD CONSTRAINT ck_area_pasto_da_represa CHECK (pasto_id IS NULL OR tipo = 'represa'),
  -- De meia tarefa de água (uns 200 m²) a mil tarefas
  ADD CONSTRAINT ck_area_cheia_informada CHECK (cheia_informada_m2 IS NULL OR (tipo = 'represa' AND cheia_informada_m2 BETWEEN 200 AND 4356000)),
  ADD CONSTRAINT ck_area_coberta CHECK (NOT coberta_plantas OR tipo = 'represa'),
  ADD CONSTRAINT ck_area_nivel CHECK ((nivel_pct IS NULL) = (nivel_em IS NULL) AND (nivel_pct IS NULL OR tipo = 'represa'));

-- O pasto da represa é da mesma fazenda e não é outra represa
CREATE FUNCTION area_conferir_pasto() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NEW.pasto_id IS NOT NULL AND NOT EXISTS (
       SELECT 1 FROM area WHERE id = NEW.pasto_id AND fazenda_id = NEW.fazenda_id AND tipo <> 'represa') THEN
    RAISE EXCEPTION 'O pasto % não é desta fazenda', NEW.pasto_id USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_area_conferir_pasto BEFORE INSERT OR UPDATE OF pasto_id, fazenda_id ON area
  FOR EACH ROW EXECUTE FUNCTION area_conferir_pasto();

CREATE TABLE nivel_represa (
  id          bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id  uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  area_id     uuid        NOT NULL REFERENCES area (id) ON DELETE CASCADE,
  -- Como estava, de 0 (vazia) a 100 (cheia), na mesma escala da cisterna
  nivel_pct   smallint    NOT NULL CHECK (nivel_pct BETWEEN 0 AND 100),
  -- Dia em que o produtor viu
  data        date        NOT NULL,
  usuario_id  uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  envio       uuid,
  criado_em   timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX ix_nivel_represa_area ON nivel_represa (area_id, data DESC, id DESC);
CREATE UNIQUE INDEX ux_nivel_represa_envio ON nivel_represa (fazenda_id, envio) WHERE envio IS NOT NULL;

-- Só represa da mesma fazenda
CREATE FUNCTION nivel_represa_conferir() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM area WHERE id = NEW.area_id AND fazenda_id = NEW.fazenda_id AND tipo = 'represa') THEN
    RAISE EXCEPTION 'A área % não é represa desta fazenda', NEW.area_id USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_nivel_represa_conferir BEFORE INSERT ON nivel_represa
  FOR EACH ROW EXECUTE FUNCTION nivel_represa_conferir();

-- Não se edita nem se apaga: corrige-se informando de novo
CREATE FUNCTION nivel_represa_imutavel() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  RAISE EXCEPTION 'O nível da represa não se edita nem se apaga: informe de novo';
END $$;
CREATE TRIGGER tg_nivel_represa_imutavel BEFORE UPDATE OR DELETE ON nivel_represa
  FOR EACH ROW EXECUTE FUNCTION nivel_represa_imutavel();

-- O resumo na área é sempre o mais recente (pelo dia; no mesmo dia, o último informado)
CREATE FUNCTION nivel_represa_resumir() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  UPDATE area a SET nivel_pct = n.nivel_pct, nivel_em = n.data
  FROM (SELECT nivel_pct, data FROM nivel_represa WHERE area_id = NEW.area_id ORDER BY data DESC, id DESC LIMIT 1) n
  WHERE a.id = NEW.area_id;
  RETURN NULL;
END $$;
CREATE TRIGGER tg_nivel_represa_resumir AFTER INSERT ON nivel_represa
  FOR EACH ROW EXECUTE FUNCTION nivel_represa_resumir();
