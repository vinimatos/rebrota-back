-- Apagar um lote de vez (só o suporte, para cadastro de teste): o lote e tudo o que foi lançado nele
-- (lugares, pesagens, ração, edições). O histórico continua protegido contra apagar uma linha solta; a única
-- exceção é esta função, que marca na transação qual lote está sendo apagado (rebrota.apagar_lote) e as
-- travas deixam passar só as linhas desse lote.

CREATE FUNCTION apagando_o_lote(lote uuid) RETURNS boolean LANGUAGE sql STABLE AS
$$ SELECT coalesce(current_setting('rebrota.apagar_lote', true), '') = lote::text $$;

CREATE OR REPLACE FUNCTION lote_local_so_fechar() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'DELETE' THEN
    IF apagando_o_lote(OLD.lote_id) THEN RETURN OLD; END IF;
    RAISE EXCEPTION 'O histórico de onde o lote esteve não pode ser apagado';
  END IF;
  IF OLD.ate IS NOT NULL OR NEW.ate IS NULL
     OR NEW.lote_id <> OLD.lote_id OR NEW.area_id IS DISTINCT FROM OLD.area_id OR NEW.desde <> OLD.desde THEN
    RAISE EXCEPTION 'O histórico de onde o lote esteve só pode ser fechado, nunca editado';
  END IF;
  RETURN NEW;
END $$;

CREATE OR REPLACE FUNCTION suplemento_so_fechar() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'DELETE' THEN
    IF apagando_o_lote(OLD.lote_id) THEN RETURN OLD; END IF;
    RAISE EXCEPTION 'O registro do que o lote come não pode ser apagado';
  END IF;
  IF OLD.ate IS NOT NULL OR NEW.ate IS NULL
     OR NEW.lote_id <> OLD.lote_id OR NEW.tipo <> OLD.tipo OR NEW.nome IS DISTINCT FROM OLD.nome
     OR NEW.kg_dia_por_animal <> OLD.kg_dia_por_animal OR NEW.preco_kg IS DISTINCT FROM OLD.preco_kg OR NEW.desde <> OLD.desde THEN
    RAISE EXCEPTION 'O registro do que o lote come só pode ser encerrado, nunca editado';
  END IF;
  RETURN NEW;
END $$;

CREATE OR REPLACE FUNCTION pesagem_imutavel() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'DELETE' AND apagando_o_lote(OLD.lote_id) THEN RETURN OLD; END IF;
  RAISE EXCEPTION 'Pesagem não se edita nem se apaga: registre uma correção';
END $$;

-- Apaga o lote e tudo dele numa transação. Devolve quantas linhas saíram de cada tabela (nulo: lote não existe).
CREATE FUNCTION apagar_lote_de_vez(lote uuid) RETURNS TABLE (locais int, pesagens int, suplementos int, alteracoes int)
LANGUAGE plpgsql AS $$
BEGIN
  PERFORM 1 FROM lote l WHERE l.id = lote FOR UPDATE;
  IF NOT FOUND THEN RETURN; END IF;
  PERFORM set_config('rebrota.apagar_lote', lote::text, true);
  DELETE FROM lote_local ll WHERE ll.lote_id = lote;
  GET DIAGNOSTICS locais = ROW_COUNT;
  -- As correções apontam para pesagens do mesmo lote: saem todas no mesmo comando
  DELETE FROM pesagem p WHERE p.lote_id = lote;
  GET DIAGNOSTICS pesagens = ROW_COUNT;
  DELETE FROM suplemento s WHERE s.lote_id = lote;
  GET DIAGNOSTICS suplementos = ROW_COUNT;
  DELETE FROM lote_alteracao a WHERE a.lote_id = lote;
  GET DIAGNOSTICS alteracoes = ROW_COUNT;
  DELETE FROM lote l WHERE l.id = lote;
  PERFORM set_config('rebrota.apagar_lote', '', true);
  RETURN NEXT;
END $$;
