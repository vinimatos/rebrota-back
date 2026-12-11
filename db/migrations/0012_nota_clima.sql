-- Contexto do clima na região (El Niño, La Niña, poeira do Saara, umidade da Amazônia...), mostrado ao
-- produtor como nota discreta no painel e no histórico. É dado, não código: a fase do fenômeno muda, e a
-- equipe atualiza pela área técnica ("Clima na região") sem novo deploy. A nota vale de inicio a fim
-- (fim nulo = até ser encerrada) nas UFs listadas (lista vazia = todas). Notas antigas ficam guardadas e
-- voltam a aparecer no histórico do período em que valeram.
CREATE TABLE nota_clima (
  id              bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fenomeno        text        NOT NULL CHECK (fenomeno IN ('el_nino', 'la_nina', 'neutro', 'poeira_do_saara', 'umidade_da_amazonia', 'outro')),
  texto           text        NOT NULL CHECK (length(btrim(texto)) BETWEEN 10 AND 280),
  fonte           text        NOT NULL CHECK (length(btrim(fonte)) BETWEEN 3 AND 160),
  inicio          date        NOT NULL,
  fim             date        CHECK (fim IS NULL OR fim >= inicio),
  ufs             text[]      NOT NULL DEFAULT '{}' CHECK (ufs <@ ARRAY['AC','AL','AP','AM','BA','CE','DF','ES','GO','MA','MT','MS','MG','PA','PB','PR','PE','PI','RJ','RN','RS','RO','RR','SC','SP','SE','TO']::text[]),
  atualizado_por  uuid        REFERENCES usuario (id) ON DELETE SET NULL,
  atualizado_em   timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX ix_nota_clima_periodo ON nota_clima (inicio, fim);

-- Primeira nota: El Niño forte em novembro de 2026 (boletim da NOAA de 12/11/2026, pico esperado entre
-- novembro de 2026 e janeiro de 2027). No semiárido costuma reduzir a chuva. Revisar o fim na área técnica
-- a cada boletim novo.
INSERT INTO nota_clima (fenomeno, texto, fonte, inicio, fim, ufs) VALUES (
  'el_nino',
  'O período atual coincide com um El Niño forte, que costuma trazer menos chuva para o semiárido. É contexto da região, não previsão para a sua fazenda.',
  'NOAA, boletim de 12 de novembro de 2026',
  '2026-11-01', '2027-02-28',
  ARRAY['AL','BA','CE','MA','PB','PE','PI','RN','SE']);
