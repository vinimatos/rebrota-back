-- Venda e comida ampliadas (Entrega 6).
--
-- 1. Venda: quantos animais, o peso, o preço (pela arroba ou o total), o comprador e o dia. Vender todos encerra o lote
--    com o motivo "vendido"; vender parte baixa a quantidade (registrada como a edição do lote). Daí saem a margem do
--    lote e o histórico de preços recebidos. Não se apaga; sai com cancelado_em só a venda parcial (a de todos
--    encerrou o lote: corrige-se reabrindo o lote pelo suporte).
-- 2. Reserva no campo: palma e capineira plantadas, com as toneladas que o produtor estima ter para cortar. O corte
--    baixa a reserva e entra no estoque como entrada (sem custo: já é da fazenda), sem lançar duas vezes.
--    Capineira entra como tipo de comida (de volume, como silagem, palma e feno).
-- 3. Análise da água: o que o laboratório mediu e o que ele concluiu, de uma represa ou de uma fonte da manutenção.
--
-- Para desfazer: DROP TABLE analise_agua, corte_reserva, reserva_campo, venda; voltar os CHECK de tipo sem 'capineira'.

ALTER TABLE racao_compra   DROP CONSTRAINT racao_compra_tipo_check;
ALTER TABLE racao_contagem DROP CONSTRAINT racao_contagem_tipo_check;
ALTER TABLE racao_saida    DROP CONSTRAINT racao_saida_tipo_check;
ALTER TABLE suplemento     DROP CONSTRAINT suplemento_tipo_check;
ALTER TABLE racao_compra   ADD CONSTRAINT racao_compra_tipo_check
  CHECK (tipo IN ('sal_mineral', 'proteinado', 'proteico_energetico', 'racao', 'silagem', 'palma', 'feno', 'capineira', 'outro'));
ALTER TABLE racao_contagem ADD CONSTRAINT racao_contagem_tipo_check
  CHECK (tipo IN ('sal_mineral', 'proteinado', 'proteico_energetico', 'racao', 'silagem', 'palma', 'feno', 'capineira', 'outro'));
ALTER TABLE racao_saida    ADD CONSTRAINT racao_saida_tipo_check
  CHECK (tipo IN ('sal_mineral', 'proteinado', 'proteico_energetico', 'racao', 'silagem', 'palma', 'feno', 'capineira', 'outro'));
ALTER TABLE suplemento     ADD CONSTRAINT suplemento_tipo_check
  CHECK (tipo IN ('sal_mineral', 'proteinado', 'proteico_energetico', 'racao', 'silagem', 'palma', 'feno', 'capineira', 'outro'));

-- ------------------------------------------------------------------ venda
CREATE TABLE venda (
  id             bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id     uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  lote_id        uuid        NOT NULL REFERENCES lote (id) ON DELETE RESTRICT,
  data           date        NOT NULL,
  animais        integer     NOT NULL CHECK (animais BETWEEN 1 AND 100000),
  peso_medio_kg  numeric(6, 1) CHECK (peso_medio_kg IS NULL OR peso_medio_kg BETWEEN 1 AND 2000),
  preco_arroba   numeric(10, 2) CHECK (preco_arroba IS NULL OR preco_arroba > 0),
  valor          numeric(14, 2) NOT NULL CHECK (valor > 0),
  comprador      text        CHECK (comprador IS NULL OR length(btrim(comprador)) BETWEEN 1 AND 80),
  -- Vendeu todos: o lote foi encerrado junto
  encerrou_lote  boolean     NOT NULL,
  usuario_id     uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em      timestamptz NOT NULL DEFAULT now(),
  envio          uuid,
  cancelado_em   timestamptz,
  cancelado_por  uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  CHECK ((cancelado_em IS NULL) = (cancelado_por IS NULL)),
  CHECK (NOT encerrou_lote OR cancelado_em IS NULL)
);
CREATE INDEX ix_venda_fazenda ON venda (fazenda_id, data DESC, id DESC);
CREATE UNIQUE INDEX ux_venda_envio ON venda (lote_id, envio) WHERE envio IS NOT NULL;

-- ------------------------------------------------------------------ reserva_campo e corte_reserva
CREATE TABLE reserva_campo (
  id             bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id     uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  tipo           text        NOT NULL CHECK (tipo IN ('palma', 'capineira')),
  nome           text        NOT NULL CHECK (length(btrim(nome)) BETWEEN 1 AND 60),
  area_id        uuid        REFERENCES area (id) ON DELETE SET NULL,
  -- Quanto o produtor estima ter para cortar, e quando estimou (uma nova estimativa troca a anterior)
  toneladas      numeric(10, 1) NOT NULL CHECK (toneladas > 0 AND toneladas <= 100000),
  estimado_em    date        NOT NULL,
  usuario_id     uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em      timestamptz NOT NULL DEFAULT now(),
  envio          uuid,
  cancelado_em   timestamptz,
  cancelado_por  uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  CHECK ((cancelado_em IS NULL) = (cancelado_por IS NULL))
);
CREATE INDEX ix_reserva_campo_fazenda ON reserva_campo (fazenda_id) WHERE cancelado_em IS NULL;
CREATE UNIQUE INDEX ux_reserva_campo_envio ON reserva_campo (fazenda_id, envio) WHERE envio IS NOT NULL;

CREATE TABLE corte_reserva (
  id             bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id     uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  reserva_id     bigint      NOT NULL REFERENCES reserva_campo (id) ON DELETE RESTRICT,
  data           date        NOT NULL,
  kg             numeric(12, 1) NOT NULL CHECK (kg > 0 AND kg <= 10000000),
  usuario_id     uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em      timestamptz NOT NULL DEFAULT now(),
  envio          uuid,
  cancelado_em   timestamptz,
  cancelado_por  uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  CHECK ((cancelado_em IS NULL) = (cancelado_por IS NULL))
);
CREATE INDEX ix_corte_reserva ON corte_reserva (reserva_id, data DESC);
CREATE UNIQUE INDEX ux_corte_reserva_envio ON corte_reserva (reserva_id, envio) WHERE envio IS NOT NULL;

-- ------------------------------------------------------------------ analise_agua
CREATE TABLE analise_agua (
  id             bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id     uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  -- De uma represa (área) ou de uma fonte da manutenção (cisterna, poço...), uma das duas
  area_id        uuid        REFERENCES area (id) ON DELETE RESTRICT,
  estrutura_id   bigint      REFERENCES estrutura (id) ON DELETE RESTRICT,
  data           date        NOT NULL,
  laboratorio    text        CHECK (laboratorio IS NULL OR length(btrim(laboratorio)) BETWEEN 1 AND 80),
  -- O que o laudo trouxe, como veio (sem conta do app em cima)
  salinidade     text        CHECK (salinidade IS NULL OR length(btrim(salinidade)) BETWEEN 1 AND 40),
  ph             numeric(4, 2) CHECK (ph IS NULL OR ph BETWEEN 0 AND 14),
  solidos_mg_l   numeric(10, 1) CHECK (solidos_mg_l IS NULL OR solidos_mg_l >= 0),
  -- A conclusão do laboratório (ou do técnico) para o gado
  conclusao      text        NOT NULL CHECK (conclusao IN ('propria', 'com_restricao', 'impropria', 'sem_conclusao')),
  observacao     text        CHECK (observacao IS NULL OR char_length(observacao) <= 500),
  usuario_id     uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em      timestamptz NOT NULL DEFAULT now(),
  envio          uuid,
  cancelado_em   timestamptz,
  cancelado_por  uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  CHECK ((area_id IS NULL) <> (estrutura_id IS NULL)),
  CHECK ((cancelado_em IS NULL) = (cancelado_por IS NULL))
);
CREATE INDEX ix_analise_agua_fazenda ON analise_agua (fazenda_id, data DESC);
CREATE UNIQUE INDEX ux_analise_agua_envio ON analise_agua (fazenda_id, envio) WHERE envio IS NOT NULL;

-- Nada destas tabelas se apaga (a saída é cancelado_em)
CREATE FUNCTION entrega6_sem_apagar() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  RAISE EXCEPTION 'Este registro não pode ser apagado: use a exclusão (cancelado_em)';
END $$;
CREATE TRIGGER tg_venda_sem_apagar BEFORE DELETE ON venda FOR EACH ROW EXECUTE FUNCTION entrega6_sem_apagar();
CREATE TRIGGER tg_reserva_sem_apagar BEFORE DELETE ON reserva_campo FOR EACH ROW EXECUTE FUNCTION entrega6_sem_apagar();
CREATE TRIGGER tg_corte_reserva_sem_apagar BEFORE DELETE ON corte_reserva FOR EACH ROW EXECUTE FUNCTION entrega6_sem_apagar();
CREATE TRIGGER tg_analise_sem_apagar BEFORE DELETE ON analise_agua FOR EACH ROW EXECUTE FUNCTION entrega6_sem_apagar();
