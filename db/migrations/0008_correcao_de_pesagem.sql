-- Corrigir uma pesagem lançada errada sem apagar nada: a correção é uma pesagem nova que aponta para a
-- antiga (corrige_id). As contas usam só as pesagens que não foram corrigidas; a antiga fica guardada.
ALTER TABLE pesagem ADD COLUMN corrige_id bigint REFERENCES pesagem (id) ON DELETE RESTRICT;
-- Uma pesagem só pode ser corrigida uma vez (a correção pode ser corrigida de novo)
CREATE UNIQUE INDEX ux_pesagem_corrige ON pesagem (corrige_id) WHERE corrige_id IS NOT NULL;

-- A correção tem de ser do mesmo lote
CREATE FUNCTION pesagem_conferir_correcao() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NEW.corrige_id IS NOT NULL AND NOT EXISTS (SELECT 1 FROM pesagem WHERE id = NEW.corrige_id AND lote_id = NEW.lote_id) THEN
    RAISE EXCEPTION 'A pesagem corrigida (%) não é do lote %', NEW.corrige_id, NEW.lote_id;
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_pesagem_correcao BEFORE INSERT ON pesagem
  FOR EACH ROW EXECUTE FUNCTION pesagem_conferir_correcao();

-- Pesagem não se edita nem se apaga: corrige-se com outra
CREATE FUNCTION pesagem_imutavel() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  RAISE EXCEPTION 'Pesagem não se edita nem se apaga: registre uma correção';
END $$;
CREATE TRIGGER tg_pesagem_imutavel BEFORE UPDATE OR DELETE ON pesagem
  FOR EACH ROW EXECUTE FUNCTION pesagem_imutavel();
