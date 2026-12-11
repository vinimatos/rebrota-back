-- Quanto o lote vai dar (pedido do Cássio): a compra e as metas do lote de corte. Com o peso e o ganho por dia, o app
-- diz quando o lote chega em cada fase (recria até ~15 arrobas, engorda até o peso de venda), o custo até a venda, a
-- arroba que empata e o lucro ou o prejuízo pela arroba de hoje. A conta é do Core (ServicoResultadoDoLote); aqui fica
-- só o que o produtor informou.
--
-- Uma conta por lote. Segue as regras dos lançamentos (0024): corrige-se no lugar, com o antes e o depois no rastro
-- (alteracao) e quem fez; o campo envio não deixa gravar duas vezes; não se apaga (só junto com o lote apagado de vez
-- pelo suporte, ou com a fazenda).
--
-- Para desfazer (antes de haver contas em produção):
--   DROP TABLE lote_conta; DROP FUNCTION lote_conta_conferir, lote_conta_nao_apaga;
--   voltar alteracao_registro_check ao de 0064.

CREATE TABLE lote_conta (
  id                    bigint        GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id            uuid          NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  lote_id               uuid          NOT NULL REFERENCES lote (id) ON DELETE CASCADE,
  -- O que pagou pelo lote todo (ou quanto valia, se nasceu na fazenda) e quantos animais entraram
  valor_compra          numeric(14, 2) NOT NULL CHECK (valor_compra > 0 AND valor_compra <= 1000000000),
  animais_compra        integer       NOT NULL CHECK (animais_compra BETWEEN 1 AND 100000),
  -- Peso médio de cada animal na entrada
  peso_entrada_kg       numeric(6, 1) NOT NULL CHECK (peso_entrada_kg BETWEEN 20 AND 1500),
  data_entrada          date          NOT NULL,
  -- Metas em arrobas do produtor (peso vivo ÷ 30): recria até (nula: sem recria) e venda com
  meta_recria_arrobas   numeric(4, 1) CHECK (meta_recria_arrobas BETWEEN 1 AND 60),
  meta_venda_arrobas    numeric(4, 1) NOT NULL CHECK (meta_venda_arrobas BETWEEN 1 AND 60),
  -- Ganho por dia de cada fase (nulo: o das pesagens do lote)
  ganho_recria_kg_dia   numeric(4, 2) CHECK (ganho_recria_kg_dia > 0 AND ganho_recria_kg_dia <= 3),
  ganho_engorda_kg_dia  numeric(4, 2) CHECK (ganho_engorda_kg_dia > 0 AND ganho_engorda_kg_dia <= 3),
  -- Gasto com suplemento do lote todo até a venda (nulo: não informado)
  suplemento            numeric(14, 2) CHECK (suplemento >= 0 AND suplemento <= 1000000000),
  -- Custo da fazenda por cabeça por mês (nulo: a parte do lote nos custos fixos lançados)
  custo_mes_cabeca      numeric(10, 2) CHECK (custo_mes_cabeca >= 0 AND custo_mes_cabeca <= 100000),
  usuario_id            uuid          NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em             timestamptz   NOT NULL DEFAULT now(),
  atualizado_em         timestamptz,
  atualizado_por        uuid          REFERENCES usuario (id) ON DELETE RESTRICT,
  cancelado_em          timestamptz,
  cancelado_por         uuid          REFERENCES usuario (id) ON DELETE RESTRICT,
  envio                 uuid,
  CONSTRAINT ck_lote_conta_metas CHECK (meta_recria_arrobas IS NULL OR meta_recria_arrobas < meta_venda_arrobas)
);
-- Uma conta por lote
CREATE UNIQUE INDEX ux_lote_conta_lote ON lote_conta (lote_id) WHERE cancelado_em IS NULL;
CREATE UNIQUE INDEX ux_lote_conta_envio ON lote_conta (fazenda_id, envio) WHERE envio IS NOT NULL;
CREATE INDEX ix_lote_conta_fazenda ON lote_conta (fazenda_id);

-- O lote é da fazenda da conta, e a conta não troca de lote
CREATE FUNCTION lote_conta_conferir() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'UPDATE' AND NEW.lote_id <> OLD.lote_id THEN
    RAISE EXCEPTION 'A conta não troca de lote' USING ERRCODE = 'check_violation';
  END IF;
  IF TG_OP = 'INSERT' AND NOT EXISTS (SELECT 1 FROM lote l WHERE l.id = NEW.lote_id AND l.fazenda_id = NEW.fazenda_id) THEN
    RAISE EXCEPTION 'O lote da conta precisa ser da mesma fazenda' USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_lote_conta_conferir BEFORE INSERT OR UPDATE ON lote_conta FOR EACH ROW EXECUTE FUNCTION lote_conta_conferir();

-- Como os lançamentos: corrige-se com o rastro e quem fez
CREATE TRIGGER tg_lote_conta_corrigir BEFORE UPDATE ON lote_conta FOR EACH ROW EXECUTE FUNCTION lancamento_antes_de_corrigir();
CREATE TRIGGER tg_lote_conta_rastro AFTER UPDATE ON lote_conta FOR EACH ROW EXECUTE FUNCTION lancamento_registrar_alteracao();

-- Não se apaga: só junto com a fazenda ou com o lote apagado de vez pelo suporte (apagar_lote_de_vez, 0015)
CREATE FUNCTION lote_conta_nao_apaga() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF EXISTS (SELECT 1 FROM fazenda WHERE id = OLD.fazenda_id)
     AND coalesce(current_setting('rebrota.apagar_lote', true), '') <> OLD.lote_id::text THEN
    RAISE EXCEPTION 'A conta do lote não se apaga: corrija os valores (fica no histórico)';
  END IF;
  RETURN OLD;
END $$;
CREATE TRIGGER tg_lote_conta_nao_apaga BEFORE DELETE ON lote_conta FOR EACH ROW EXECUTE FUNCTION lote_conta_nao_apaga();

ALTER TABLE alteracao DROP CONSTRAINT alteracao_registro_check;
ALTER TABLE alteracao ADD CONSTRAINT alteracao_registro_check
  CHECK (registro IN ('racao_compra', 'racao_contagem', 'racao_saida', 'custo_fixo', 'protocolo', 'despesa', 'leite_producao', 'leite_venda',
                      'ingrediente', 'lote_conta'));
