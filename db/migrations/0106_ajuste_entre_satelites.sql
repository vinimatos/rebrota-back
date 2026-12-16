-- Ajuste do Landsat para a escala do Sentinel-2, medido em cada fazenda pelo job do satélite.
--
-- O job diário (pipeline/job_satelite.py) passa a ler também o Landsat 8 e 9, que dá mais fotos no tempo nublado. O
-- NDVI e o NDTI do Landsat não saem iguais aos do Sentinel-2 no mesmo pasto e no mesmo dia (na Campo Formoso, 0,077
-- acima no NDVI): sem o ajuste, trocar de satélite pareceria o pasto mudando. A reta Sentinel-2 = a + b × Landsat é a
-- mesma do analisar_fazenda.py --landsat (pipeline/harmonizar.py), medida nos dias em que os dois passaram com até 3
-- dias de diferença e a área 80% limpa. O job mede uma vez por fazenda, com o histórico desde 2018, grava aqui e aplica
-- nas cenas seguintes. O banco guarda o Landsat já ajustado (como no arquivo do script).
--
-- Fazenda com menos de 15 pares (áreas pequenas demais para o pixel de 30 m, por exemplo) fica com usado = false: o
-- Landsat não entra, e o job tenta medir de novo depois de um mês. Para medir de novo na hora (desenho muito mudado,
-- reta suspeita): DELETE FROM ajuste_satelite WHERE fazenda_id = '...'.
--
-- Para desfazer: DROP TABLE ajuste_satelite;

CREATE TABLE ajuste_satelite (
  fazenda_id   uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  -- Grupo de sensor: "oli" é o Landsat 8 e 9 (o 5 e o 7 ficaram de fora, ver pipeline/landsat.py)
  grupo        text        NOT NULL CHECK (grupo IN ('oli')),
  indice       text        NOT NULL CHECK (indice IN ('ndvi', 'ndti')),
  a            double precision NOT NULL,
  b            double precision NOT NULL,
  pares        integer     NOT NULL CHECK (pares >= 0),
  -- Diferença típica Landsat − Sentinel-2 no mesmo dia, antes e depois do ajuste (mediana do erro absoluto)
  erro_antes   double precision,
  erro_depois  double precision,
  usado        boolean     NOT NULL,
  medido_em    timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (fazenda_id, grupo, indice),
  -- Reta usada só com pares suficientes e sem inclinação absurda (a da Campo Formoso: a = −0,12, b = 1,09)
  CONSTRAINT ck_ajuste_satelite_usado CHECK (NOT usado OR (pares >= 15 AND b BETWEEN 0.5 AND 2 AND a BETWEEN -0.5 AND 0.5))
);
