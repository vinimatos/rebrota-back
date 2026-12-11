-- Consulta por CAR (perfis Técnico de campo e Agente de crédito).
--
-- 1. usuario.perfil passa a aceitar 'tecnico' (técnico de campo, o "gestor de obra" que acompanha a fazenda) e 'credito'
--    (agente de crédito). Os dois atendem muitas fazendas e não são donos de nenhuma: informam o número do CAR e recebem um
--    relatório do imóvel montado com dados públicos (SICAR e INPE).
-- 2. consulta_car: uma consulta é a foto do que as fontes diziam naquele momento. Não se edita nem se apaga (gatilho);
--    para atualizar, faz-se uma consulta nova. Guarda quem consultou, quando, o código normalizado, os campos do SICAR (e a
--    resposta inteira em jsonb, para o caso de o serviço ganhar campos), o contorno em SIRGAS 2000 (EPSG:4674), a área
--    calculada no banco e a situação de cada fonte. Só se grava consulta com o imóvel achado no SICAR: sem ele não há
--    contorno para cruzar com nada.
-- 3. consulta_car_ocorrencia: o que caiu dentro do imóvel (desmatamento do PRODES, unidade de conservação, terra
--    indígena), com o polígono recebido e a área dentro do imóvel calculada aqui (gatilho). O que não toca o imóvel não
--    entra. Um polígono do INPE (uuid) aparece uma vez por consulta.
-- Fase 3 (o agente de crédito ver dados do Rebrota com autorização do produtor): o código fica solto da fazenda e
-- indexado; a autorização entra numa tabela própria, sem mexer nestas.
--
-- Para desfazer: DROP TABLE consulta_car_ocorrencia, consulta_car; DROP FUNCTION consulta_car_imutavel,
--                consulta_car_ocorrencia_area; voltar o CHECK de usuario.perfil para ('produtor', 'admin').

ALTER TABLE usuario DROP CONSTRAINT usuario_perfil_check;
ALTER TABLE usuario ADD CONSTRAINT usuario_perfil_check CHECK (perfil IN ('produtor', 'admin', 'tecnico', 'credito'));

CREATE TABLE consulta_car (
  id                  uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
  usuario_id          uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  consultado_em       timestamptz NOT NULL DEFAULT now(),
  -- UF-IBGE(7)-32 hexadecimais, já sem pontos e em maiúsculas; os dois primeiros dígitos do IBGE são o código da UF
  codigo              text        NOT NULL CHECK (
                        codigo ~ '^(AC|AL|AP|AM|BA|CE|DF|ES|GO|MA|MT|MS|MG|PA|PB|PR|PE|PI|RJ|RN|RS|RO|RR|SC|SP|SE|TO)-[0-9]{7}-[0-9A-F]{32}$'),
  uf                  text        NOT NULL GENERATED ALWAYS AS (left(codigo, 2)) STORED,
  -- Campos do SICAR (camada sicar_imoveis_{uf} do GeoServer do CAR)
  status_imovel       text        CHECK (length(status_imovel) <= 20),
  condicao            text        CHECK (length(condicao) <= 200),
  area_declarada_ha   numeric(14, 4) CHECK (area_declarada_ha >= 0),
  municipio           text        CHECK (length(municipio) <= 120),
  cod_municipio_ibge  integer     CHECK (cod_municipio_ibge BETWEEN 1000000 AND 9999999),
  modulos_fiscais     numeric(10, 2) CHECK (modulos_fiscais >= 0),
  tipo_imovel         text        CHECK (length(tipo_imovel) <= 20),
  criado_no_car       timestamptz,
  atualizado_no_car   timestamptz,
  sicar_campos        jsonb       NOT NULL,
  geom                geometry(MultiPolygon, 4674) NOT NULL,
  -- Área do desenho, como no resto do sistema (geodésica)
  area_ha             numeric(14, 4) NOT NULL GENERATED ALWAYS AS (round((ST_Area(geom::geography) / 10000.0)::numeric, 4)) STORED
                      CHECK (area_ha >= 0),
  -- Bioma onde fica o imóvel (ponto dentro do contorno), pelo limite de biomas do INPE
  bioma               text        CHECK (bioma IN ('amazonia', 'caatinga', 'cerrado', 'mata_atlantica', 'pampa', 'pantanal')),
  -- Situação de cada fonte na hora da consulta: ok, fora_do_ar (não respondeu, demorou ou mudou o formato) ou sem_dado
  -- (a fonte não cobre o lugar)
  situacao_prodes     text        NOT NULL CHECK (situacao_prodes IN ('ok', 'fora_do_ar', 'sem_dado')),
  situacao_areas_protegidas text  NOT NULL CHECK (situacao_areas_protegidas IN ('ok', 'fora_do_ar', 'sem_dado')),
  CHECK (cod_municipio_ibge IS NULL OR substr(codigo, 4, 7) = cod_municipio_ibge::text)
);
-- "Minhas consultas" e o mesmo CAR nas últimas 24 horas
CREATE INDEX ix_consulta_car_usuario ON consulta_car (usuario_id, consultado_em DESC);
CREATE INDEX ix_consulta_car_codigo ON consulta_car (codigo, consultado_em DESC);

CREATE TABLE consulta_car_ocorrencia (
  id              bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  consulta_id     uuid        NOT NULL REFERENCES consulta_car (id) ON DELETE RESTRICT,
  fonte           text        NOT NULL CHECK (fonte IN ('prodes', 'unidade_conservacao', 'terra_indigena')),
  bioma           text        CHECK (bioma IN ('amazonia', 'caatinga', 'cerrado', 'mata_atlantica', 'pampa', 'pantanal')),
  -- Identificador na fonte (uuid do polígono no INPE)
  id_externo      text        NOT NULL CHECK (length(id_externo) BETWEEN 1 AND 200),
  -- Nome da unidade de conservação ou da terra indígena
  nome            text        CHECK (length(nome) <= 300),
  -- Desmatamento: ano do PRODES (agosto do ano anterior a julho deste) e a data da imagem que o mostrou
  ano             integer     CHECK (ano BETWEEN 1985 AND 2100),
  data_imagem     date,
  satelite        text        CHECK (length(satelite) <= 60),
  sensor          text        CHECK (length(sensor) <= 60),
  geom            geometry(MultiPolygon, 4674) NOT NULL,
  area_poligono_ha numeric(14, 4) NOT NULL GENERATED ALWAYS AS (round((ST_Area(geom::geography) / 10000.0)::numeric, 4)) STORED,
  -- Preenchida pelo gatilho: a parte do polígono que cai dentro do imóvel
  area_dentro_ha  numeric(14, 4) NOT NULL DEFAULT 0 CHECK (area_dentro_ha >= 0),
  CHECK (fonte <> 'prodes' OR ano IS NOT NULL)
);
CREATE UNIQUE INDEX ux_consulta_car_ocorrencia ON consulta_car_ocorrencia (consulta_id, fonte, id_externo);

-- A área dentro do imóvel sai do PostGIS, nunca do que a aplicação mandou; o que não toca o imóvel é recusado
CREATE FUNCTION consulta_car_ocorrencia_area() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE imovel geometry;
BEGIN
  SELECT geom INTO imovel FROM consulta_car WHERE id = NEW.consulta_id;
  IF imovel IS NULL OR NOT ST_Intersects(NEW.geom, imovel) THEN
    RAISE EXCEPTION 'A ocorrência não toca o imóvel da consulta' USING ERRCODE = 'check_violation';
  END IF;
  NEW.area_dentro_ha := round((ST_Area(ST_Intersection(NEW.geom, imovel)::geography) / 10000.0)::numeric, 4);
  RETURN NEW;
END $$;
CREATE TRIGGER tg_consulta_car_ocorrencia_area BEFORE INSERT ON consulta_car_ocorrencia
  FOR EACH ROW EXECUTE FUNCTION consulta_car_ocorrencia_area();

-- A consulta é a foto de um momento: não se altera nem se apaga
CREATE FUNCTION consulta_car_imutavel() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  RAISE EXCEPTION 'A consulta por CAR não se altera nem se apaga: faça uma consulta nova';
END $$;
CREATE TRIGGER tg_consulta_car_imutavel BEFORE UPDATE OR DELETE ON consulta_car
  FOR EACH ROW EXECUTE FUNCTION consulta_car_imutavel();
CREATE TRIGGER tg_consulta_car_ocorrencia_imutavel BEFORE UPDATE OR DELETE ON consulta_car_ocorrencia
  FOR EACH ROW EXECUTE FUNCTION consulta_car_imutavel();
