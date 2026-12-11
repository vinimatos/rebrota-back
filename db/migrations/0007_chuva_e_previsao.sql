-- Chuva e previsão do tempo, para cruzar com a resposta do pasto. Por fazenda (a chuva do CHIRPS tem
-- pixel de cerca de 5 km; a previsão é de um ponto dentro da fazenda).

-- ------------------------------------------------------------------ chuva_diaria
-- Chuva que caiu. fonte: chirps_v3_sat / chirps_v3_rnl (script Python, enviado como CSV) ou
-- pluviometro (lançada pelo produtor, numa próxima versão).
CREATE TABLE chuva_diaria (
  fazenda_id  uuid        NOT NULL REFERENCES fazenda (id) ON DELETE RESTRICT,
  data        date        NOT NULL,
  mm          numeric(6, 1) NOT NULL CHECK (mm BETWEEN 0 AND 1000),
  fonte       text        NOT NULL CHECK (fonte IN ('chirps_v3_sat', 'chirps_v3_rnl', 'pluviometro')),
  gravado_em  timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (fazenda_id, data, fonte)
);

-- ------------------------------------------------------------------ previsao_chuva
-- Cada previsão fica guardada (uma por fazenda, dia de emissão e dia previsto): com o tempo, dá para
-- comparar o que foi previsto com o que choveu e com a resposta do pasto.
CREATE TABLE previsao_chuva (
  fazenda_id     uuid        NOT NULL REFERENCES fazenda (id) ON DELETE RESTRICT,
  emitida_em     date        NOT NULL,
  data_prevista  date        NOT NULL CHECK (data_prevista >= emitida_em),
  mm             numeric(6, 1) NOT NULL CHECK (mm BETWEEN 0 AND 1000),
  chance         integer     CHECK (chance IS NULL OR chance BETWEEN 0 AND 100),
  fonte          text        NOT NULL CHECK (fonte IN ('open_meteo_ecmwf')),
  gravado_em     timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (fazenda_id, emitida_em, data_prevista, fonte)
);
CREATE INDEX ix_previsao_recente ON previsao_chuva (fazenda_id, emitida_em DESC);
