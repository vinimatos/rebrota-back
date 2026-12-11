-- Consulta por CAR: fontes novas.
--
-- 1. consulta_car ganha a situação de cada fonte nova (ok, fora_do_ar, sem_dado; nula nas consultas de antes desta
--    migration): alertas de desmatamento do MapBiomas Alerta, processos minerários da ANM (SIGMINE), áreas declaradas
--    no CAR (camadas temáticas da consulta pública do SICAR), certificação do INCRA (SIGEF e SNCI), uso e cobertura do
--    solo e pastagem do MapBiomas e relevo (Copernicus DEM). Guarda também a referência de cada dado (coleção e ano do
--    MapBiomas, data da carga da base da ANM), as retificações do CAR e os números do relevo. A consulta continua não
--    se alterando nem se apagando.
-- 2. consulta_car_ocorrencia passa a aceitar alerta_mapbiomas, mineracao, sigef e snci, com a data de publicação do
--    alerta e a fase, a substância, o titular (só pessoa jurídica) e o uso do processo minerário.
-- 3. consulta_car_camada: as classes de um mapa dentro do imóvel (o que o CAR declara, o uso do solo, a idade e o vigor
--    da pastagem, a declividade). O desenho que chega é recortado pelo contorno do imóvel aqui (gatilho) e a área de
--    cada classe é geodésica, como no resto do sistema. Não se altera nem se apaga.
-- 4. base_mineracao_processo e base_carga: a base de processos minerários da ANM (dados abertos, por UF), carregada pelo
--    script pipeline/carregar_sigmine.py. É uma base de referência: a carga de uma UF troca os processos dela. Cada
--    consulta guarda a própria cópia do que cruzou o imóvel (consulta_car_ocorrencia), então a troca não muda consulta
--    já feita. O nome do titular só é gravado quando é pessoa jurídica (o script não grava nome de pessoa física).
--
-- Para desfazer: DROP TABLE consulta_car_camada, base_mineracao_processo, base_carga; DROP FUNCTION
--                consulta_car_camada_recorte; ALTER TABLE consulta_car DROP COLUMN situacao_alertas ... declividade_media_pct;
--                ALTER TABLE consulta_car_ocorrencia DROP COLUMN data_publicacao, fase, substancia, titular, uso; voltar o
--                CHECK de fonte para o da 0055.

ALTER TABLE consulta_car
  ADD COLUMN situacao_alertas      text CHECK (situacao_alertas IN ('ok', 'fora_do_ar', 'sem_dado')),
  ADD COLUMN situacao_mineracao    text CHECK (situacao_mineracao IN ('ok', 'fora_do_ar', 'sem_dado')),
  ADD COLUMN situacao_car_temas    text CHECK (situacao_car_temas IN ('ok', 'fora_do_ar', 'sem_dado')),
  ADD COLUMN situacao_certificacao text CHECK (situacao_certificacao IN ('ok', 'fora_do_ar', 'sem_dado')),
  ADD COLUMN situacao_cobertura    text CHECK (situacao_cobertura IN ('ok', 'fora_do_ar', 'sem_dado')),
  ADD COLUMN situacao_pastagem     text CHECK (situacao_pastagem IN ('ok', 'fora_do_ar', 'sem_dado')),
  ADD COLUMN situacao_relevo       text CHECK (situacao_relevo IN ('ok', 'fora_do_ar', 'sem_dado')),
  -- Dia da carga da base da ANM usada no cruzamento
  ADD COLUMN mineracao_base_em     date,
  -- Retificações do CAR (consulta pública do SICAR): quantas e a data da última
  ADD COLUMN car_retificacoes      integer CHECK (car_retificacoes >= 0),
  ADD COLUMN car_ultima_retificacao date,
  -- Referência dos mapas: "MapBiomas Coleção 11" e o ano do mapa; o modelo de elevação usado
  ADD COLUMN cobertura_referencia  text CHECK (length(cobertura_referencia) <= 200),
  ADD COLUMN cobertura_ano         integer CHECK (cobertura_ano BETWEEN 1985 AND 2100),
  ADD COLUMN pastagem_referencia   text CHECK (length(pastagem_referencia) <= 200),
  ADD COLUMN pastagem_ano          integer CHECK (pastagem_ano BETWEEN 1985 AND 2100),
  ADD COLUMN relevo_referencia     text CHECK (length(relevo_referencia) <= 200),
  ADD COLUMN altitude_minima_m     numeric(7, 1),
  ADD COLUMN altitude_maxima_m     numeric(7, 1),
  ADD COLUMN altitude_media_m      numeric(7, 1),
  ADD COLUMN declividade_media_pct numeric(6, 1) CHECK (declividade_media_pct >= 0),
  ADD CONSTRAINT consulta_car_mineracao_base CHECK (situacao_mineracao IS DISTINCT FROM 'ok' OR mineracao_base_em IS NOT NULL),
  ADD CONSTRAINT consulta_car_relevo_numeros CHECK (situacao_relevo IS DISTINCT FROM 'ok'
    OR (altitude_minima_m IS NOT NULL AND altitude_maxima_m IS NOT NULL AND altitude_media_m IS NOT NULL
        AND declividade_media_pct IS NOT NULL AND altitude_minima_m <= altitude_maxima_m));

ALTER TABLE consulta_car_ocorrencia DROP CONSTRAINT consulta_car_ocorrencia_fonte_check;
ALTER TABLE consulta_car_ocorrencia
  ADD CONSTRAINT consulta_car_ocorrencia_fonte_check
    CHECK (fonte IN ('prodes', 'unidade_conservacao', 'terra_indigena', 'embargo_ibama', 'embargo_icmbio',
                     'alerta_mapbiomas', 'mineracao', 'sigef', 'snci')),
  -- Alerta: data em que o MapBiomas publicou (a de detecção fica em data_evento)
  ADD COLUMN data_publicacao date,
  -- Processo minerário (ANM)
  ADD COLUMN fase       text CHECK (length(fase) <= 120),
  ADD COLUMN substancia text CHECK (length(substancia) <= 200),
  ADD COLUMN titular    text CHECK (length(titular) <= 300),
  ADD COLUMN uso        text CHECK (length(uso) <= 120),
  ADD CONSTRAINT consulta_car_ocorrencia_alerta CHECK (fonte <> 'alerta_mapbiomas' OR data_evento IS NOT NULL);

CREATE TABLE consulta_car_camada (
  id          bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  consulta_id uuid        NOT NULL REFERENCES consulta_car (id) ON DELETE RESTRICT,
  -- car_tema: o que o CAR declara (app, rl_proposta, vegetacao_nativa...); cobertura: classe do MapBiomas (código);
  -- pastagem_idade: anos; pastagem_vigor: 1 baixo, 2 médio, 3 alto; declividade: classe da Embrapa
  camada      text        NOT NULL CHECK (camada IN ('car_tema', 'cobertura', 'pastagem_idade', 'pastagem_vigor', 'declividade')),
  classe      text        NOT NULL CHECK (length(classe) BETWEEN 1 AND 60),
  -- Já recortado pelo contorno do imóvel (gatilho)
  geom        geometry(MultiPolygon, 4674) NOT NULL,
  area_ha     numeric(14, 4) NOT NULL GENERATED ALWAYS AS (round((ST_Area(geom::geography) / 10000.0)::numeric, 4)) STORED
);
CREATE UNIQUE INDEX ux_consulta_car_camada ON consulta_car_camada (consulta_id, camada, classe);

-- O desenho que chega (pixels do mapa, camada do CAR) é recortado pelo imóvel aqui; o que cai fora não entra
CREATE FUNCTION consulta_car_camada_recorte() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE imovel geometry;
BEGIN
  SELECT geom INTO imovel FROM consulta_car WHERE id = NEW.consulta_id;
  IF imovel IS NULL THEN
    RAISE EXCEPTION 'A camada não é de uma consulta' USING ERRCODE = 'check_violation';
  END IF;
  NEW.geom := ST_Multi(ST_CollectionExtract(ST_MakeValid(ST_Intersection(ST_MakeValid(NEW.geom), imovel)), 3));
  IF NEW.geom IS NULL OR ST_IsEmpty(NEW.geom) OR ST_Area(NEW.geom) = 0 THEN
    RETURN NULL;
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_consulta_car_camada_recorte BEFORE INSERT ON consulta_car_camada
  FOR EACH ROW EXECUTE FUNCTION consulta_car_camada_recorte();
CREATE TRIGGER tg_consulta_car_camada_imutavel BEFORE UPDATE OR DELETE ON consulta_car_camada
  FOR EACH ROW EXECUTE FUNCTION consulta_car_imutavel();

-- Base de processos minerários da ANM (SIGMINE, dados abertos por UF)
CREATE TABLE base_mineracao_processo (
  id                bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  uf                text        NOT NULL CHECK (uf ~ '^[A-Z]{2}$'),
  -- Número/ano do processo na ANM: "871398/2025"
  processo          text        NOT NULL CHECK (length(processo) BETWEEN 1 AND 30),
  fase              text        CHECK (length(fase) <= 120),
  substancia        text        CHECK (length(substancia) <= 200),
  -- Só pessoa jurídica (o script de carga não grava nome de pessoa física)
  titular           text        CHECK (length(titular) <= 300),
  uso               text        CHECK (length(uso) <= 120),
  ultimo_evento     text        CHECK (length(ultimo_evento) <= 500),
  area_declarada_ha numeric(14, 4),
  geom              geometry(MultiPolygon, 4674) NOT NULL
);
CREATE UNIQUE INDEX ux_base_mineracao_processo ON base_mineracao_processo (uf, processo);
CREATE INDEX ix_base_mineracao_processo_geom ON base_mineracao_processo USING gist (geom);

-- Cada carga de base de referência (quando, quantos registros, de onde): a consulta usa a última da UF
CREATE TABLE base_carga (
  id           bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  base         text        NOT NULL CHECK (base IN ('sigmine')),
  uf           text        NOT NULL CHECK (uf ~ '^[A-Z]{2}$'),
  carregado_em timestamptz NOT NULL DEFAULT now(),
  registros    integer     NOT NULL CHECK (registros >= 0),
  origem       text        NOT NULL CHECK (length(origem) <= 500)
);
CREATE INDEX ix_base_carga ON base_carga (base, uf, carregado_em DESC);
