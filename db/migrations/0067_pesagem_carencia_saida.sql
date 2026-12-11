-- Confinamento (etapa 6): carência, despesas da engorda e a saída.
--
-- 1. Carência (evento_saude.carencia_dias): os dias, depois da aplicação, em que o animal não pode ir para o abate
--    (está na bula). Só vale para vacina, vermífugo e remédio. A venda do lote avisa e pede confirmação enquanto durar.
-- 2. Despesas da engorda (despesa.ciclo_id): a compra do gado magro (reposição), o frete e o resto ligados à engorda,
--    para a conta de como foi. O ciclo é da mesma fazenda. Novas categorias: reposicao e frete.
-- 3. A saída (ciclo_confinamento.encerrado_em): quando o lote da engorda em andamento sai (vendido, morreram ou
--    encerrado), a engorda encerra junto, no mesmo dia. O banco faz isso, para nenhum caminho deixar a engorda aberta
--    com o lote fechado. Engorda encerrada tem o dia; as outras não.
--
-- Para desfazer: DROP TRIGGER tg_lote_encerra_ciclo ON lote; DROP FUNCTION lote_encerra_ciclo, despesa_ciclo_da_fazenda;
--                ALTER TABLE ciclo_confinamento DROP COLUMN encerrado_em; ALTER TABLE despesa DROP COLUMN ciclo_id (e o CHECK
--                de categoria antigo); ALTER TABLE evento_saude DROP COLUMN carencia_dias.

-- 1. Carência --------------------------------------------------------------------------------------------------------

ALTER TABLE evento_saude
  ADD COLUMN carencia_dias smallint,
  ADD CONSTRAINT ck_evento_saude_carencia CHECK (carencia_dias IS NULL
    OR (carencia_dias BETWEEN 1 AND 365 AND tipo IN ('vacina', 'vermifugo', 'tratamento')));

-- 2. Despesas da engorda ---------------------------------------------------------------------------------------------

ALTER TABLE despesa DROP CONSTRAINT despesa_categoria_check;
ALTER TABLE despesa ADD CONSTRAINT despesa_categoria_check
  CHECK (categoria IN ('medicamentos', 'mao_de_obra', 'manutencao', 'combustivel', 'compras', 'outros', 'reposicao', 'frete'));

-- O ciclo só some com a fazenda (ele sai com a exclusão lógica): a despesa vai junto. Ao ligar, a engorda é da mesma
-- fazenda e vale (a correção de uma despesa já ligada a uma engorda excluída continua aceita)
ALTER TABLE despesa ADD COLUMN ciclo_id uuid REFERENCES ciclo_confinamento (id) ON DELETE CASCADE;
CREATE INDEX ix_despesa_ciclo ON despesa (ciclo_id) WHERE ciclo_id IS NOT NULL;

CREATE FUNCTION despesa_ciclo_da_fazenda() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NEW.ciclo_id IS NOT NULL AND (TG_OP = 'INSERT' OR NEW.ciclo_id IS DISTINCT FROM OLD.ciclo_id) AND NOT EXISTS (
       SELECT 1 FROM ciclo_confinamento c WHERE c.id = NEW.ciclo_id AND c.fazenda_id = NEW.fazenda_id AND c.cancelado_em IS NULL) THEN
    RAISE EXCEPTION 'A engorda da despesa precisa ser da mesma fazenda' USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_despesa_ciclo BEFORE INSERT OR UPDATE OF ciclo_id ON despesa
  FOR EACH ROW EXECUTE FUNCTION despesa_ciclo_da_fazenda();

-- O rastro da correção leva a engorda pelo nome ("Engorda: nenhuma → Garrotes da seca"), como o lote; o número fica de fora
CREATE OR REPLACE FUNCTION despesa_registrar_alteracao() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
  controle text[] := ARRAY['fazenda_id', 'usuario_id', 'criado_em', 'atualizado_em', 'atualizado_por', 'cancelado_em', 'cancelado_por', 'envio',
                           'ciclo_id'];
  antes jsonb;
  depois jsonb;
  operacao text;
BEGIN
  IF despesa_solta_do_lote(OLD, NEW) THEN RETURN NULL; END IF;
  antes := to_jsonb(OLD) - controle || jsonb_build_object('lote', (SELECT nome FROM lote WHERE id = OLD.lote_id),
                                                          'engorda', (SELECT nome FROM ciclo_confinamento WHERE id = OLD.ciclo_id));
  depois := to_jsonb(NEW) - controle || jsonb_build_object('lote', (SELECT nome FROM lote WHERE id = NEW.lote_id),
                                                           'engorda', (SELECT nome FROM ciclo_confinamento WHERE id = NEW.ciclo_id));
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

-- 3. A saída ---------------------------------------------------------------------------------------------------------

ALTER TABLE ciclo_confinamento
  ADD COLUMN encerrado_em date,
  ADD CONSTRAINT ck_ciclo_encerrado CHECK ((status = 'encerrado') = (encerrado_em IS NOT NULL)),
  ADD CONSTRAINT ck_ciclo_encerrado_depois CHECK (encerrado_em IS NULL OR encerrado_em >= data_entrada);

-- O lote saiu (ativo → falso): a engorda em andamento dele encerra no mesmo dia (nunca antes da entrada)
CREATE FUNCTION lote_encerra_ciclo() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  UPDATE ciclo_confinamento
     SET status = 'encerrado', encerrado_em = greatest(coalesce(NEW.encerrado_em, current_date), data_entrada)
   WHERE lote_id = NEW.id AND status = 'andamento' AND cancelado_em IS NULL;
  RETURN NULL;
END $$;
CREATE TRIGGER tg_lote_encerra_ciclo AFTER UPDATE OF ativo ON lote
  FOR EACH ROW WHEN (OLD.ativo AND NOT NEW.ativo) EXECUTE FUNCTION lote_encerra_ciclo();
