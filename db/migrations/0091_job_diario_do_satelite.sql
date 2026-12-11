-- Job diário do satélite (pipeline/job_satelite.py) e faixa normal recalculada pela aplicação.
--
-- O job lê as áreas no banco e grava imagem e leitura (o contrato do README). A faixa normal continua sendo
-- calculada num lugar só, o CalculoFaixaNormal do Core: a aplicação (RecalculoDaFaixaNormal) recalcula a das áreas
-- que ganharam leitura depois da última conta, e a de todas na virada do ano (a faixa usa só os anos anteriores).
--
-- 1. area.satelite_lido_ate: até que dia o job já leu as cenas daquela área. Sem ela, uma área que nunca tem leitura
--    (pequena demais, sempre com nuvem) seria lida desde 2018 todo dia. Nula: o job lê desde o começo do histórico
--    (ou desde a última leitura que veio por arquivo).
-- 2. area.faixa_calculada_em: quando a faixa normal da área foi calculada pela última vez (pela importação do
--    arquivo ou pela rotina). As áreas que já têm faixa começam com a data dela, para não recalcular tudo na subida.
-- 3. Desenho trocado zera as duas (o banco já apaga leituras e faixa): o job lê o histórico inteiro de novo.
--
-- Para desfazer: ALTER TABLE area DROP COLUMN satelite_lido_ate, DROP COLUMN faixa_calculada_em; voltar a função
--                area_calcular_tarefas à da 0001.

ALTER TABLE area ADD COLUMN satelite_lido_ate date;
ALTER TABLE area ADD COLUMN faixa_calculada_em timestamptz;

UPDATE area a SET faixa_calculada_em = f.quando
FROM (SELECT area_id, max(atualizado_em) AS quando FROM faixa_normal GROUP BY area_id) f
WHERE f.area_id = a.id;

CREATE OR REPLACE FUNCTION area_calcular_tarefas() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  NEW.tarefas := area_em_tarefas(NEW.geom);
  IF TG_OP = 'UPDATE' AND NOT ST_Equals(NEW.geom, OLD.geom) THEN
    NEW.desenho_alterado_em := now();
    NEW.satelite_lido_ate := NULL;
    NEW.faixa_calculada_em := NULL;
  END IF;
  RETURN NEW;
END $$;

-- A rotina procura as leituras mais novas que a última conta da área
CREATE INDEX ix_leitura_area_criado ON leitura (area_id, criado_em DESC) WHERE valida;
