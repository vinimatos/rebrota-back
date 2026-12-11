-- Leite: o começo do gado de leite (e das cabras de leite) no app.
--
-- 1. Finalidade do lote: corte (o que já existia: peso, ganho, arroba) ou leite (o lote é ordenhado). Os lotes de
--    antes ficam de corte. Mudar a finalidade vai para o histórico do lote, como nome, categoria e quantidade.
-- 2. Leite do dia (leite_producao): quantos litros o lote deu no dia, somando as ordenhas, e quantos animais foram
--    ordenhados. Um lançamento por lote e por dia; corrige-se no lugar e exclui-se com rastro (como os lançamentos
--    de 0024), e o mesmo formulário enviado duas vezes (sem sinal) grava uma só.
-- 3. Venda do leite (leite_venda): o que o laticínio, a queijeira ou a associação pagou, pelos litros entregues. É da
--    fazenda (o tanque junta os lotes). Mesmas regras de correção e exclusão.
--
-- Para desfazer (antes de haver leite em produção): DROP TABLE leite_venda, leite_producao; DROP da coluna
-- lote.finalidade; voltar os CHECK de alteracao.registro, lote_alteracao.campo e passo_inicial.passo.

-- 1. Finalidade do lote ----------------------------------------------------------------------------------------------

ALTER TABLE lote ADD COLUMN finalidade text NOT NULL DEFAULT 'corte' CHECK (finalidade IN ('corte', 'leite'));

ALTER TABLE lote_alteracao DROP CONSTRAINT lote_alteracao_campo_check;
ALTER TABLE lote_alteracao ADD CONSTRAINT lote_alteracao_campo_check CHECK (campo IN ('nome', 'categoria', 'quantidade', 'finalidade'));

-- 2. Leite do dia ----------------------------------------------------------------------------------------------------

CREATE TABLE leite_producao (
  id             bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id     uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  -- Apagar o lote de vez (só o suporte, cadastro de teste) leva o leite junto
  lote_id        uuid        NOT NULL REFERENCES lote (id) ON DELETE CASCADE,
  data           date        NOT NULL,
  litros         numeric(9, 1) NOT NULL CHECK (litros > 0 AND litros <= 100000),
  animais        integer     NOT NULL CHECK (animais BETWEEN 1 AND 100000),
  usuario_id     uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em      timestamptz NOT NULL DEFAULT now(),
  atualizado_em  timestamptz,
  atualizado_por uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  cancelado_em   timestamptz,
  cancelado_por  uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  envio          uuid
);
-- Um leite por lote e por dia (o excluído não conta: lança-se de novo)
CREATE UNIQUE INDEX ux_leite_producao_dia ON leite_producao (lote_id, data) WHERE cancelado_em IS NULL;
CREATE UNIQUE INDEX ux_leite_producao_envio ON leite_producao (fazenda_id, envio) WHERE envio IS NOT NULL;
CREATE INDEX ix_leite_producao_fazenda ON leite_producao (fazenda_id, data DESC);

-- O lote é da mesma fazenda e não muda na correção (corrige-se o dia, os litros e os animais)
CREATE FUNCTION leite_producao_lote() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'UPDATE' AND NEW.lote_id <> OLD.lote_id THEN
    RAISE EXCEPTION 'O lote do leite lançado não muda: exclua e lance no lote certo';
  END IF;
  IF NOT EXISTS (SELECT 1 FROM lote l WHERE l.id = NEW.lote_id AND l.fazenda_id = NEW.fazenda_id) THEN
    RAISE EXCEPTION 'O lote do leite precisa ser da mesma fazenda';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_leite_producao_lote BEFORE INSERT OR UPDATE ON leite_producao FOR EACH ROW EXECUTE FUNCTION leite_producao_lote();

-- Não se apaga: exclui-se. Só sai junto com a fazenda ou com o lote apagado de vez pelo suporte.
CREATE FUNCTION leite_producao_nao_apaga() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF apagando_o_lote(OLD.lote_id) OR NOT EXISTS (SELECT 1 FROM fazenda WHERE id = OLD.fazenda_id) THEN
    RETURN OLD;
  END IF;
  RAISE EXCEPTION 'Lançamento não se apaga: use a exclusão (fica no histórico)';
END $$;

CREATE TRIGGER tg_leite_producao_corrigir BEFORE UPDATE ON leite_producao FOR EACH ROW EXECUTE FUNCTION lancamento_antes_de_corrigir();
CREATE TRIGGER tg_leite_producao_rastro AFTER UPDATE ON leite_producao FOR EACH ROW EXECUTE FUNCTION lancamento_registrar_alteracao();
CREATE TRIGGER tg_leite_producao_nao_apaga BEFORE DELETE ON leite_producao FOR EACH ROW EXECUTE FUNCTION leite_producao_nao_apaga();

-- 3. Venda do leite --------------------------------------------------------------------------------------------------

CREATE TABLE leite_venda (
  id             bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id     uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  -- O dia em que recebeu (o pagamento da quinzena ou do mês)
  data           date        NOT NULL,
  litros         numeric(10, 1) NOT NULL CHECK (litros > 0 AND litros <= 10000000),
  valor          numeric(12, 2) NOT NULL CHECK (valor > 0 AND valor <= 100000000),
  comprador      text        CHECK (comprador IS NULL OR length(btrim(comprador)) BETWEEN 1 AND 80),
  usuario_id     uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em      timestamptz NOT NULL DEFAULT now(),
  atualizado_em  timestamptz,
  atualizado_por uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  cancelado_em   timestamptz,
  cancelado_por  uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  envio          uuid
);
CREATE INDEX ix_leite_venda_fazenda ON leite_venda (fazenda_id, data DESC, id DESC);
CREATE UNIQUE INDEX ux_leite_venda_envio ON leite_venda (fazenda_id, envio) WHERE envio IS NOT NULL;

CREATE TRIGGER tg_leite_venda_corrigir BEFORE UPDATE ON leite_venda FOR EACH ROW EXECUTE FUNCTION lancamento_antes_de_corrigir();
CREATE TRIGGER tg_leite_venda_rastro AFTER UPDATE ON leite_venda FOR EACH ROW EXECUTE FUNCTION lancamento_registrar_alteracao();
CREATE TRIGGER tg_leite_venda_nao_apaga BEFORE DELETE ON leite_venda FOR EACH ROW EXECUTE FUNCTION lancamento_nao_apaga();

-- O rastro aceita os dois -------------------------------------------------------------------------------------------

ALTER TABLE alteracao DROP CONSTRAINT alteracao_registro_check;
ALTER TABLE alteracao ADD CONSTRAINT alteracao_registro_check
  CHECK (registro IN ('racao_compra', 'racao_contagem', 'racao_saida', 'custo_fixo', 'protocolo', 'despesa', 'leite_producao', 'leite_venda'));

-- Primeiros passos: lançar o leite de cada lote de leite ----------------------------------------------------------

ALTER TABLE passo_inicial DROP CONSTRAINT passo_inicial_passo_check;
ALTER TABLE passo_inicial ADD CONSTRAINT passo_inicial_passo_check CHECK (passo IN (
  'pastos', 'rebanho', 'pesagem', 'leite', 'agua_do_lote', 'agua_guardada', 'comida', 'contagem_estoque', 'estoque_minimo',
  'custos_fixos', 'estruturas', 'comida_no_campo', 'saude', 'nota_do_corpo', 'pluviometro', 'equipe'));
