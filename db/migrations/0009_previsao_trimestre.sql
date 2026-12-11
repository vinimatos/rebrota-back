-- Tendência de chuva para os próximos meses (previsão sazonal da Open-Meteo, modelo ECMWF SEAS5),
-- buscada pela aplicação uma vez por semana. Por mês: a chuva média prevista e a anomalia (diferença
-- para o normal do próprio modelo). Cada previsão fica guardada, para comparar depois com o que choveu.
CREATE TABLE previsao_trimestre (
  fazenda_id   uuid        NOT NULL REFERENCES fazenda (id) ON DELETE RESTRICT,
  emitida_em   date        NOT NULL,
  mes          date        NOT NULL CHECK (extract(day FROM mes) = 1),
  media        numeric(8, 2) NOT NULL,
  anomalia     numeric(8, 2) NOT NULL,
  fonte        text        NOT NULL CHECK (fonte IN ('open_meteo_seas5')),
  gravado_em   timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (fazenda_id, emitida_em, mes, fonte)
);
CREATE INDEX ix_previsao_trimestre_recente ON previsao_trimestre (fazenda_id, emitida_em DESC);
