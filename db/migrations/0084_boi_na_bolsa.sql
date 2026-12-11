-- O boi gordo na bolsa (fase 0b do "Mercado do boi", docs/mercado-do-boi.md), lido de graça no Boletim Diário da B3.
--
-- 1. preco_futuro: o preço de ajuste de cada mês de entrega do boi gordo (contrato BGI) em cada pregão. A B3 só mostra
--    os últimos ~21 pregões, então o Rebrota guarda o seu histórico. Um preço por produto, mês de entrega e pregão.
-- 2. cotacao_busca passa a guardar também as rodadas da busca na B3 (fonte 'b3_boi_futuro').
--
-- Para desfazer: DROP TABLE preco_futuro; DELETE FROM cotacao_busca WHERE fonte = 'b3_boi_futuro'; e voltar o CHECK da
-- fonte de 0062.

CREATE TABLE preco_futuro (
  id          bigint        GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  produto     text          NOT NULL CHECK (produto IN ('boi_gordo')),
  -- O código do contrato na bolsa (BGIF27: boi gordo de janeiro de 2027)
  contrato    text          NOT NULL CHECK (contrato ~ '^[A-Z]{3}[FGHJKMNQUVXZ][0-9]{2}$'),
  -- O mês de entrega, no dia 1
  vencimento  date          NOT NULL CHECK (extract(day FROM vencimento) = 1),
  pregao      date          NOT NULL,
  -- Reais por arroba
  ajuste      numeric(10, 2) NOT NULL CHECK (ajuste > 0 AND ajuste < 10000),
  fonte       text          NOT NULL CHECK (length(fonte) BETWEEN 1 AND 60),
  buscado_em  timestamptz   NOT NULL DEFAULT now(),
  UNIQUE (produto, vencimento, pregao),
  -- O mês do pregão até o mês de entrega: contrato vencido não tem ajuste
  CHECK (vencimento >= date_trunc('month', pregao)::date)
);
CREATE INDEX ix_preco_futuro_pregao ON preco_futuro (produto, pregao DESC);

ALTER TABLE cotacao_busca DROP CONSTRAINT cotacao_busca_fonte_check;
ALTER TABLE cotacao_busca ADD CONSTRAINT cotacao_busca_fonte_check CHECK (fonte IN ('seagri_ba', 'b3_boi_futuro'));
