-- Base de ML (entrega 2): previsões que os modelos do pipeline Python gravam por área, e o teste no passado
-- (backtest) de cada modelo. A web só lê: o modelo roda no pipeline, como o satélite.
-- Uma previsão é sempre uma faixa (p10, p50, p90) do índice na data alvo; o que a tela mostra depende do portão
-- (PortaoDoModelo no Core): o modelo precisa errar menos que a faixa normal do mês no teste no passado.
-- Reenviar os arquivos atualiza, sem duplicar.
-- Para desfazer: DROP TABLE previsao_modelo, avaliacao_modelo;

CREATE TABLE previsao_modelo (
  id              bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  area_id         uuid        NOT NULL REFERENCES area (id) ON DELETE CASCADE,
  -- Nome e versão do modelo ("pasto_lgbm_v1"), como o pipeline grava
  modelo          text        NOT NULL CHECK (modelo ~ '^[a-z0-9_.-]{1,60}$'),
  alvo            text        NOT NULL CHECK (alvo IN ('ndvi', 'ndti')),
  -- Data da última foto usada pelo modelo; a previsão vale para data_base + horizonte_dias
  data_base       date        NOT NULL,
  horizonte_dias  integer     NOT NULL CHECK (horizonte_dias BETWEEN 1 AND 365),
  p10             double precision NOT NULL CHECK (p10 BETWEEN -1 AND 1),
  p50             double precision NOT NULL CHECK (p50 BETWEEN -1 AND 1),
  p90             double precision NOT NULL CHECK (p90 BETWEEN -1 AND 1),
  gravado_em      timestamptz NOT NULL DEFAULT now(),
  CONSTRAINT ck_previsao_faixa CHECK (p10 <= p50 AND p50 <= p90),
  CONSTRAINT ux_previsao_modelo UNIQUE (area_id, modelo, alvo, data_base, horizonte_dias)
);

CREATE TABLE avaliacao_modelo (
  area_id          uuid        NOT NULL REFERENCES area (id) ON DELETE CASCADE,
  modelo           text        NOT NULL CHECK (modelo ~ '^[a-z0-9_.-]{1,60}$'),
  alvo             text        NOT NULL CHECK (alvo IN ('ndvi', 'ndti')),
  horizonte_dias   integer     NOT NULL CHECK (horizonte_dias BETWEEN 1 AND 365),
  -- Quantas previsões do passado foram conferidas com a foto que veio depois
  testes           integer     NOT NULL CHECK (testes > 0),
  -- Erro médio absoluto do meio da faixa (p50) e da referência (a mediana da faixa normal do mês)
  erro_modelo      double precision NOT NULL CHECK (erro_modelo >= 0),
  erro_referencia  double precision NOT NULL CHECK (erro_referencia >= 0),
  -- Em quantas das vezes (0 a 1) o que aconteceu ficou dentro da faixa p10–p90
  cobertura        double precision NOT NULL CHECK (cobertura BETWEEN 0 AND 1),
  inicio           date        NOT NULL,
  fim              date        NOT NULL,
  gravado_em       timestamptz NOT NULL DEFAULT now(),
  CONSTRAINT ck_avaliacao_periodo CHECK (inicio <= fim),
  PRIMARY KEY (area_id, modelo, alvo, horizonte_dias)
);
