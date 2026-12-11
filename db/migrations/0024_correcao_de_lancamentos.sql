-- Correção de lançamentos com rastro. O produtor erra (100 kg em vez de 80, valor trocado, dia errado) e precisa
-- corrigir sem apagar e lançar de novo. Compras, contagens e saídas de ração e os custos fixos passam a aceitar
-- correção e exclusão LÓGICA (cancelado_em: sai das contas, mas fica guardado). Cada correção ou exclusão grava
-- o antes e o depois na tabela alteracao, pelo gatilho, com quem fez (rebrota.usuario, posto pela aplicação na
-- transação). Sem quem fez, o banco recusa a mudança. O registro excluído não muda mais.
--
-- Também: a saída avulsa de ração (perda, empréstimo, uso fora dos lotes) e a trava contra envio duplicado
-- (envio: o código do formulário; o mesmo formulário enviado duas vezes grava uma só).
--
-- Para desfazer (antes de haver correções em produção): DROP TABLE alteracao, racao_saida; DROP das colunas
-- novas e dos gatilhos; recriar custo_fixo_so_parar como em 0020.

-- 1. O rastro das alterações ---------------------------------------------------------------------------------------

CREATE TABLE alteracao (
  id          bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id  uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  registro    text        NOT NULL CHECK (registro IN ('racao_compra', 'racao_contagem', 'racao_saida', 'custo_fixo', 'protocolo')),
  registro_id bigint      NOT NULL,
  operacao    text        NOT NULL CHECK (operacao IN ('corrigiu', 'excluiu', 'parou')),
  antes       jsonb       NOT NULL,
  depois      jsonb,
  usuario_id  uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  em          timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX ix_alteracao_registro ON alteracao (registro, registro_id, em DESC, id DESC);
CREATE INDEX ix_alteracao_fazenda ON alteracao (fazenda_id, em DESC, id DESC);

-- O rastro não se edita
CREATE FUNCTION alteracao_imutavel() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  RAISE EXCEPTION 'O histórico de alterações não pode ser editado';
END $$;
CREATE TRIGGER tg_alteracao_imutavel BEFORE UPDATE ON alteracao FOR EACH ROW EXECUTE FUNCTION alteracao_imutavel();

-- Quem está alterando: posto pela aplicação com set_config('rebrota.usuario', id, true) na transação
CREATE FUNCTION usuario_da_alteracao() RETURNS uuid LANGUAGE plpgsql STABLE AS $$
DECLARE
  valor text := nullif(current_setting('rebrota.usuario', true), '');
BEGIN
  IF valor IS NULL THEN
    RAISE EXCEPTION 'Alteração sem responsável: informe rebrota.usuario na transação';
  END IF;
  RETURN valor::uuid;
END $$;

-- 2. Colunas de correção e exclusão lógica --------------------------------------------------------------------------

ALTER TABLE racao_compra
  ADD COLUMN atualizado_em  timestamptz,
  ADD COLUMN atualizado_por uuid REFERENCES usuario (id) ON DELETE RESTRICT,
  ADD COLUMN cancelado_em   timestamptz,
  ADD COLUMN cancelado_por  uuid REFERENCES usuario (id) ON DELETE RESTRICT,
  ADD COLUMN envio          uuid;
ALTER TABLE racao_contagem
  ADD COLUMN atualizado_em  timestamptz,
  ADD COLUMN atualizado_por uuid REFERENCES usuario (id) ON DELETE RESTRICT,
  ADD COLUMN cancelado_em   timestamptz,
  ADD COLUMN cancelado_por  uuid REFERENCES usuario (id) ON DELETE RESTRICT,
  ADD COLUMN envio          uuid;
ALTER TABLE custo_fixo
  ADD COLUMN atualizado_em  timestamptz,
  ADD COLUMN atualizado_por uuid REFERENCES usuario (id) ON DELETE RESTRICT,
  ADD COLUMN cancelado_em   timestamptz,
  ADD COLUMN cancelado_por  uuid REFERENCES usuario (id) ON DELETE RESTRICT,
  ADD COLUMN envio          uuid;
ALTER TABLE protocolo
  ADD COLUMN atualizado_em  timestamptz,
  ADD COLUMN atualizado_por uuid REFERENCES usuario (id) ON DELETE RESTRICT;

-- 3. Saída avulsa de ração (fora do que os lotes comem) -------------------------------------------------------------

CREATE TABLE racao_saida (
  id             bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id     uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  tipo           text        NOT NULL CHECK (tipo IN ('sal_mineral', 'proteinado', 'proteico_energetico', 'racao', 'silagem', 'palma', 'outro')),
  nome           text        CHECK (nome IS NULL OR length(btrim(nome)) BETWEEN 1 AND 60),
  kg             numeric(12, 3) NOT NULL CHECK (kg > 0 AND kg <= 1000000),
  motivo         text        NOT NULL CHECK (motivo IN ('perda', 'emprestimo', 'outro_uso')),
  descricao      text        CHECK (descricao IS NULL OR length(btrim(descricao)) BETWEEN 1 AND 60),
  data           date        NOT NULL,
  usuario_id     uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em      timestamptz NOT NULL DEFAULT now(),
  atualizado_em  timestamptz,
  atualizado_por uuid REFERENCES usuario (id) ON DELETE RESTRICT,
  cancelado_em   timestamptz,
  cancelado_por  uuid REFERENCES usuario (id) ON DELETE RESTRICT,
  envio          uuid
);
CREATE INDEX ix_racao_saida_fazenda ON racao_saida (fazenda_id, data DESC, id DESC);

-- 4. Envio duplicado (toque duplo no "Salvar", internet que reenvia) grava uma vez só ---------------------------------

CREATE UNIQUE INDEX ux_racao_compra_envio ON racao_compra (fazenda_id, envio) WHERE envio IS NOT NULL;
CREATE UNIQUE INDEX ux_racao_contagem_envio ON racao_contagem (fazenda_id, envio) WHERE envio IS NOT NULL;
CREATE UNIQUE INDEX ux_racao_saida_envio ON racao_saida (fazenda_id, envio) WHERE envio IS NOT NULL;
CREATE UNIQUE INDEX ux_custo_fixo_envio ON custo_fixo (fazenda_id, envio) WHERE envio IS NOT NULL;

-- 5. A correção, no banco ------------------------------------------------------------------------------------------

-- O custo fixo deixa de ser "só parar": agora se corrige e se exclui (com rastro)
DROP TRIGGER tg_custo_fixo_so_parar ON custo_fixo;
DROP FUNCTION custo_fixo_so_parar();

-- Antes de mudar: o excluído não muda mais; dono, fazenda e criação não mudam nunca; quem corrige fica marcado
CREATE FUNCTION lancamento_antes_de_corrigir() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
  quem uuid := usuario_da_alteracao();
BEGIN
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

-- Depois de mudar: o antes e o depois no rastro (sem as colunas de controle)
CREATE FUNCTION lancamento_registrar_alteracao() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
  controle text[] := ARRAY['fazenda_id', 'usuario_id', 'criado_em', 'atualizado_em', 'atualizado_por', 'cancelado_em', 'cancelado_por', 'envio'];
  antes jsonb := to_jsonb(OLD) - controle;
  depois jsonb := to_jsonb(NEW) - controle;
  operacao text;
BEGIN
  IF NEW.cancelado_em IS NOT NULL THEN
    operacao := 'excluiu';
    depois := NULL;
  ELSIF TG_TABLE_NAME = 'custo_fixo' AND (antes - 'ate_mes') = (depois - 'ate_mes')
        AND antes -> 'ate_mes' = 'null'::jsonb AND depois -> 'ate_mes' <> 'null'::jsonb THEN
    operacao := 'parou';
  ELSIF antes = depois THEN
    RETURN NULL; -- nada mudou de fato: não suja o rastro
  ELSE
    operacao := 'corrigiu';
  END IF;
  INSERT INTO alteracao (fazenda_id, registro, registro_id, operacao, antes, depois, usuario_id)
  VALUES (NEW.fazenda_id, TG_TABLE_NAME, NEW.id, operacao, antes, depois, NEW.atualizado_por);
  RETURN NULL;
END $$;

CREATE TRIGGER tg_racao_compra_corrigir BEFORE UPDATE ON racao_compra FOR EACH ROW EXECUTE FUNCTION lancamento_antes_de_corrigir();
CREATE TRIGGER tg_racao_compra_rastro AFTER UPDATE ON racao_compra FOR EACH ROW EXECUTE FUNCTION lancamento_registrar_alteracao();
CREATE TRIGGER tg_racao_contagem_corrigir BEFORE UPDATE ON racao_contagem FOR EACH ROW EXECUTE FUNCTION lancamento_antes_de_corrigir();
CREATE TRIGGER tg_racao_contagem_rastro AFTER UPDATE ON racao_contagem FOR EACH ROW EXECUTE FUNCTION lancamento_registrar_alteracao();
CREATE TRIGGER tg_racao_saida_corrigir BEFORE UPDATE ON racao_saida FOR EACH ROW EXECUTE FUNCTION lancamento_antes_de_corrigir();
CREATE TRIGGER tg_racao_saida_rastro AFTER UPDATE ON racao_saida FOR EACH ROW EXECUTE FUNCTION lancamento_registrar_alteracao();
CREATE TRIGGER tg_custo_fixo_corrigir BEFORE UPDATE ON custo_fixo FOR EACH ROW EXECUTE FUNCTION lancamento_antes_de_corrigir();
CREATE TRIGGER tg_custo_fixo_rastro AFTER UPDATE ON custo_fixo FOR EACH ROW EXECUTE FUNCTION lancamento_registrar_alteracao();

-- Lançamento financeiro e de estoque não se apaga de verdade: exclui-se (cancelado_em). Só vai junto com a fazenda.
CREATE FUNCTION lancamento_nao_apaga() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF EXISTS (SELECT 1 FROM fazenda WHERE id = OLD.fazenda_id) THEN
    RAISE EXCEPTION 'Lançamento não se apaga: use a exclusão (fica no histórico)';
  END IF;
  RETURN OLD;
END $$;
CREATE TRIGGER tg_racao_compra_nao_apaga BEFORE DELETE ON racao_compra FOR EACH ROW EXECUTE FUNCTION lancamento_nao_apaga();
CREATE TRIGGER tg_racao_contagem_nao_apaga BEFORE DELETE ON racao_contagem FOR EACH ROW EXECUTE FUNCTION lancamento_nao_apaga();
CREATE TRIGGER tg_racao_saida_nao_apaga BEFORE DELETE ON racao_saida FOR EACH ROW EXECUTE FUNCTION lancamento_nao_apaga();
CREATE TRIGGER tg_custo_fixo_nao_apaga BEFORE DELETE ON custo_fixo FOR EACH ROW EXECUTE FUNCTION lancamento_nao_apaga();

-- Protocolo: a correção (nome, fase e semanas juntos) é gravada no rastro pela aplicação, na mesma transação.
-- Aqui, só a marca de quem corrigiu. Apagar continua barrado pelo banco quando um lote usou (suplemento.protocolo_id).
CREATE FUNCTION protocolo_antes_de_corrigir() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NEW.fazenda_id <> OLD.fazenda_id OR NEW.usuario_id <> OLD.usuario_id OR NEW.criado_em <> OLD.criado_em THEN
    RAISE EXCEPTION 'Fazenda, autor e data de criação do protocolo não mudam';
  END IF;
  NEW.atualizado_em := now();
  NEW.atualizado_por := usuario_da_alteracao();
  RETURN NEW;
END $$;
CREATE TRIGGER tg_protocolo_corrigir BEFORE UPDATE ON protocolo FOR EACH ROW EXECUTE FUNCTION protocolo_antes_de_corrigir();
