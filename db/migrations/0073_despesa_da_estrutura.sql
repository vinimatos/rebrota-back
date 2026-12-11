-- A compra da estrutura nas despesas: o produtor não lança duas vezes nem esquece de lançar.
-- A despesa pode ficar ligada à estrutura que foi comprada (estrutura_id): lançada no cadastro da estrutura ("Quanto
-- custou a compra"), pelo "Lançar a compra" da ficha ou ligada depois a uma despesa já lançada com o mesmo valor. A
-- ficha mostra a compra lançada no lugar de "Lançar a compra". A ligação segue as regras dos lançamentos (0024/0025):
-- corrige-se no lugar, com o antes e o depois no rastro ("Estrutura: nenhuma → Cochos de tonel").
--
-- Para desfazer: DROP TRIGGER tg_despesa_estrutura ON despesa; DROP FUNCTION despesa_estrutura_da_fazenda;
--                ALTER TABLE despesa DROP COLUMN estrutura_id; voltar despesa_registrar_alteracao à de 0067.

-- Sem ON DELETE: a estrutura não se apaga (0028); no apagar de vez da fazenda, as duas saem no mesmo comando
ALTER TABLE despesa ADD COLUMN estrutura_id bigint REFERENCES estrutura (id);
CREATE INDEX ix_despesa_estrutura ON despesa (estrutura_id) WHERE estrutura_id IS NOT NULL;

-- Ao ligar, a estrutura é da mesma fazenda e está na lista (a correção de uma despesa já ligada continua aceita)
CREATE FUNCTION despesa_estrutura_da_fazenda() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NEW.estrutura_id IS NOT NULL AND (TG_OP = 'INSERT' OR NEW.estrutura_id IS DISTINCT FROM OLD.estrutura_id)
     AND NOT EXISTS (SELECT 1 FROM estrutura e WHERE e.id = NEW.estrutura_id AND e.fazenda_id = NEW.fazenda_id AND e.cancelado_em IS NULL) THEN
    RAISE EXCEPTION 'A estrutura da despesa precisa ser da mesma fazenda e estar na lista';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_despesa_estrutura BEFORE INSERT OR UPDATE OF estrutura_id ON despesa
  FOR EACH ROW EXECUTE FUNCTION despesa_estrutura_da_fazenda();

-- O rastro leva o nome da estrutura, como o do lote e o da engorda
CREATE OR REPLACE FUNCTION despesa_registrar_alteracao() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
  controle text[] := ARRAY['fazenda_id', 'usuario_id', 'criado_em', 'atualizado_em', 'atualizado_por', 'cancelado_em', 'cancelado_por', 'envio',
                           'ciclo_id', 'estrutura_id'];
  antes jsonb;
  depois jsonb;
  operacao text;
BEGIN
  IF despesa_solta_do_lote(OLD, NEW) THEN RETURN NULL; END IF;
  antes := to_jsonb(OLD) - controle || jsonb_build_object('lote', (SELECT nome FROM lote WHERE id = OLD.lote_id),
                                                          'engorda', (SELECT nome FROM ciclo_confinamento WHERE id = OLD.ciclo_id),
                                                          'estrutura', (SELECT nome FROM estrutura WHERE id = OLD.estrutura_id));
  depois := to_jsonb(NEW) - controle || jsonb_build_object('lote', (SELECT nome FROM lote WHERE id = NEW.lote_id),
                                                           'engorda', (SELECT nome FROM ciclo_confinamento WHERE id = NEW.ciclo_id),
                                                           'estrutura', (SELECT nome FROM estrutura WHERE id = NEW.estrutura_id));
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
