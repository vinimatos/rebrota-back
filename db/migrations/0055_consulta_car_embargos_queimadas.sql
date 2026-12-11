-- Consulta por CAR: embargos, autos de infração e focos de queimada.
--
-- 1. consulta_car ganha a situação de cada fonte nova (ok, fora_do_ar, sem_dado). Nula nas consultas feitas antes
--    desta migration: o relatório diz que elas não traziam essas fontes (a consulta não se altera; faz-se outra).
--    queimadas_desde guarda o primeiro ano procurado.
-- 2. consulta_car_ocorrencia passa a aceitar os embargos (polígonos) do IBAMA e do ICMBio, com o número do termo ou
--    do auto, a data, a descrição e se o desenho foi feito a partir de um ponto (local aproximado). Nome, CPF e CNPJ de
--    quem foi embargado não são pedidos às fontes nem gravados.
-- 3. consulta_car_ponto: autos de infração do IBAMA e focos de queimada do INPE (pontos) dentro do imóvel ou a até
--    1 km dele. A distância sai do PostGIS (gatilho; 0 dentro do imóvel) e o que passa de 1 km é recusado. O foco é o
--    centro do pixel do satélite (cerca de 1 km no de referência), por isso a faixa em volta. Não se altera nem se apaga.
--
-- Para desfazer: DROP TABLE consulta_car_ponto; DROP FUNCTION consulta_car_ponto_distancia; ALTER TABLE consulta_car
--                DROP COLUMN situacao_embargos, situacao_autos, situacao_queimadas, queimadas_desde; ALTER TABLE
--                consulta_car_ocorrencia DROP COLUMN numero, data_evento, descricao, local_aproximado; voltar o CHECK de
--                fonte para ('prodes', 'unidade_conservacao', 'terra_indigena').

ALTER TABLE consulta_car
  ADD COLUMN situacao_embargos  text CHECK (situacao_embargos IN ('ok', 'fora_do_ar', 'sem_dado')),
  ADD COLUMN situacao_autos     text CHECK (situacao_autos IN ('ok', 'fora_do_ar', 'sem_dado')),
  ADD COLUMN situacao_queimadas text CHECK (situacao_queimadas IN ('ok', 'fora_do_ar', 'sem_dado')),
  ADD COLUMN queimadas_desde    integer CHECK (queimadas_desde BETWEEN 1998 AND 2100),
  ADD CONSTRAINT consulta_car_queimadas_desde CHECK (situacao_queimadas IS NULL OR queimadas_desde IS NOT NULL);

ALTER TABLE consulta_car_ocorrencia DROP CONSTRAINT consulta_car_ocorrencia_fonte_check;
ALTER TABLE consulta_car_ocorrencia
  ADD CONSTRAINT consulta_car_ocorrencia_fonte_check
    CHECK (fonte IN ('prodes', 'unidade_conservacao', 'terra_indigena', 'embargo_ibama', 'embargo_icmbio')),
  -- Termo de embargo (IBAMA) ou auto de infração (ICMBio), com a série: "454357-C"
  ADD COLUMN numero           text CHECK (length(numero) <= 40),
  ADD COLUMN data_evento      date,
  ADD COLUMN descricao        text CHECK (length(descricao) <= 1000),
  -- O IBAMA desenhou o embargo a partir de um ponto: a área é aproximada
  ADD COLUMN local_aproximado boolean NOT NULL DEFAULT false;

CREATE TABLE consulta_car_ponto (
  id          bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  consulta_id uuid        NOT NULL REFERENCES consulta_car (id) ON DELETE RESTRICT,
  fonte       text        NOT NULL CHECK (fonte IN ('auto_infracao', 'foco_queimada')),
  id_externo  text        NOT NULL CHECK (length(id_externo) BETWEEN 1 AND 200),
  -- Dia do auto ou da passagem do satélite (horário de Brasília)
  data        date,
  numero      text        CHECK (length(numero) <= 40),
  descricao   text        CHECK (length(descricao) <= 1000),
  -- Auto: tipo (Flora, Fauna...), situação no IBAMA e valor da multa
  tipo        text        CHECK (length(tipo) <= 120),
  situacao    text        CHECK (length(situacao) <= 120),
  valor       numeric(16, 2) CHECK (valor >= 0),
  satelite    text        CHECK (length(satelite) <= 60),
  geom        geometry(Point, 4674) NOT NULL,
  -- Preenchida pelo gatilho: metros até o imóvel (0 dentro dele)
  distancia_m numeric(8, 1) NOT NULL DEFAULT 0 CHECK (distancia_m BETWEEN 0 AND 1000)
);
CREATE UNIQUE INDEX ux_consulta_car_ponto ON consulta_car_ponto (consulta_id, fonte, id_externo);

CREATE FUNCTION consulta_car_ponto_distancia() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE imovel geometry;
BEGIN
  SELECT geom INTO imovel FROM consulta_car WHERE id = NEW.consulta_id;
  IF imovel IS NULL OR NOT ST_DWithin(NEW.geom::geography, imovel::geography, 1000) THEN
    RAISE EXCEPTION 'O ponto fica a mais de 1 km do imóvel da consulta' USING ERRCODE = 'check_violation';
  END IF;
  NEW.distancia_m := CASE WHEN ST_Intersects(NEW.geom, imovel) THEN 0
                          ELSE least(round(ST_Distance(NEW.geom::geography, imovel::geography)::numeric, 1), 1000) END;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_consulta_car_ponto_distancia BEFORE INSERT ON consulta_car_ponto
  FOR EACH ROW EXECUTE FUNCTION consulta_car_ponto_distancia();
CREATE TRIGGER tg_consulta_car_ponto_imutavel BEFORE UPDATE OR DELETE ON consulta_car_ponto
  FOR EACH ROW EXECUTE FUNCTION consulta_car_imutavel();
