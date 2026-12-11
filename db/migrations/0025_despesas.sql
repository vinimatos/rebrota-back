-- Despesas da fazenda que não se repetem todo mês: remédio e vacina, diária, conserto, combustível, compra de
-- equipamento. Ligam-se a um lote quando foram dele (vacina do lote, por exemplo). A ração comprada continua em
-- racao_compra (Alimentação e estoque): o relatório financeiro soma as duas, sem lançar duas vezes.
-- Mesmas regras dos outros lançamentos (0024): corrige-se e exclui-se com rastro, nunca se apaga.
--
-- Para desfazer (antes de haver despesas em produção): DROP TABLE despesa; voltar o CHECK de alteracao.registro.

CREATE TABLE despesa (
  id             bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id     uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  categoria      text        NOT NULL CHECK (categoria IN ('medicamentos', 'mao_de_obra', 'manutencao', 'combustivel', 'compras', 'outros')),
  descricao      text        CHECK (descricao IS NULL OR length(btrim(descricao)) BETWEEN 1 AND 60),
  valor          numeric(12, 2) NOT NULL CHECK (valor > 0 AND valor <= 10000000),
  data           date        NOT NULL,
  -- O lote apagado de vez (cadastrado por engano) solta a despesa, que continua valendo para a fazenda
  lote_id        uuid        REFERENCES lote (id) ON DELETE SET NULL,
  usuario_id     uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em      timestamptz NOT NULL DEFAULT now(),
  atualizado_em  timestamptz,
  atualizado_por uuid REFERENCES usuario (id) ON DELETE RESTRICT,
  cancelado_em   timestamptz,
  cancelado_por  uuid REFERENCES usuario (id) ON DELETE RESTRICT,
  envio          uuid
);
CREATE INDEX ix_despesa_fazenda ON despesa (fazenda_id, data DESC, id DESC);
CREATE INDEX ix_despesa_lote ON despesa (lote_id) WHERE lote_id IS NOT NULL;
CREATE UNIQUE INDEX ux_despesa_envio ON despesa (fazenda_id, envio) WHERE envio IS NOT NULL;

-- O lote da despesa é da mesma fazenda
CREATE FUNCTION despesa_lote_da_fazenda() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NEW.lote_id IS NOT NULL AND NOT EXISTS (SELECT 1 FROM lote l WHERE l.id = NEW.lote_id AND l.fazenda_id = NEW.fazenda_id) THEN
    RAISE EXCEPTION 'O lote da despesa precisa ser da mesma fazenda';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_despesa_lote BEFORE INSERT OR UPDATE OF lote_id ON despesa FOR EACH ROW EXECUTE FUNCTION despesa_lote_da_fazenda();

-- O rastro aceita a despesa
ALTER TABLE alteracao DROP CONSTRAINT alteracao_registro_check;
ALTER TABLE alteracao ADD CONSTRAINT alteracao_registro_check
  CHECK (registro IN ('racao_compra', 'racao_contagem', 'racao_saida', 'custo_fixo', 'protocolo', 'despesa'));

-- Apagar o lote de vez solta a despesa (lote_id vira nulo pelo ON DELETE SET NULL): não é correção do produtor,
-- então passa sem responsável e sem rastro. Qualquer outra mudança segue a regra dos lançamentos de 0024.
CREATE FUNCTION despesa_solta_do_lote(antigo despesa, novo despesa) RETURNS boolean LANGUAGE sql STABLE AS $$
  SELECT novo.lote_id IS NULL AND antigo.lote_id IS NOT NULL AND apagando_o_lote(antigo.lote_id)
     AND (to_jsonb(novo) - 'lote_id') = (to_jsonb(antigo) - 'lote_id')
$$;

CREATE FUNCTION despesa_antes_de_corrigir() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
  quem uuid;
BEGIN
  IF despesa_solta_do_lote(OLD, NEW) THEN RETURN NEW; END IF;
  quem := usuario_da_alteracao();
  IF OLD.cancelado_em IS NOT NULL THEN
    RAISE EXCEPTION 'Lançamento excluído não pode ser alterado';
  END IF;
  IF NEW.fazenda_id <> OLD.fazenda_id OR NEW.usuario_id <> OLD.usuario_id OR NEW.criado_em <> OLD.criado_em
     OR NEW.envio IS DISTINCT FROM OLD.envio THEN
    RAISE EXCEPTION 'Fazenda, autor e data de criação do lançamento não mudam';
  END IF;
  IF NEW.cancelado_em IS NOT NULL THEN
    NEW.cancelado_em := now();
    NEW.cancelado_por := quem;
  ELSE
    NEW.cancelado_por := NULL;
  END IF;
  NEW.atualizado_em := now();
  NEW.atualizado_por := quem;
  RETURN NEW;
END $$;

CREATE FUNCTION despesa_registrar_alteracao() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
  controle text[] := ARRAY['fazenda_id', 'usuario_id', 'criado_em', 'atualizado_em', 'atualizado_por', 'cancelado_em', 'cancelado_por', 'envio'];
  antes jsonb;
  depois jsonb;
  operacao text;
BEGIN
  IF despesa_solta_do_lote(OLD, NEW) THEN RETURN NULL; END IF;
  -- O lote vai com o nome, para o rastro ler "Lote: Garrotes → Bezerros"
  antes := to_jsonb(OLD) - controle || jsonb_build_object('lote', (SELECT nome FROM lote WHERE id = OLD.lote_id));
  depois := to_jsonb(NEW) - controle || jsonb_build_object('lote', (SELECT nome FROM lote WHERE id = NEW.lote_id));
  IF NEW.cancelado_em IS NOT NULL THEN
    operacao := 'excluiu';
    depois := NULL;
  ELSIF antes = depois THEN
    RETURN NULL;
  ELSE
    operacao := 'corrigiu';
  END IF;
  INSERT INTO alteracao (fazenda_id, registro, registro_id, operacao, antes, depois, usuario_id)
  VALUES (NEW.fazenda_id, 'despesa', NEW.id, operacao, antes, depois, NEW.atualizado_por);
  RETURN NULL;
END $$;

CREATE TRIGGER tg_despesa_corrigir BEFORE UPDATE ON despesa FOR EACH ROW EXECUTE FUNCTION despesa_antes_de_corrigir();
CREATE TRIGGER tg_despesa_rastro AFTER UPDATE ON despesa FOR EACH ROW EXECUTE FUNCTION despesa_registrar_alteracao();
CREATE TRIGGER tg_despesa_nao_apaga BEFORE DELETE ON despesa FOR EACH ROW EXECUTE FUNCTION lancamento_nao_apaga();
