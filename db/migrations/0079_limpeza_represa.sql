-- Limpeza de represa como obra: no semiárido a represa enche de lama e o produtor chama um trator (ou uma pá
-- carregadeira) para tirar a lama antes das chuvas. É planejamento, orçamento (horas de máquina) e gasto como qualquer
-- obra, e fica ligada à represa que vai ser limpa.
--
-- Reverter (à mão):
--   ALTER TABLE melhoria DROP CONSTRAINT ck_melhoria_represa; ALTER TABLE melhoria DROP COLUMN represa_id;
--   voltar melhoria_tipo_check ao de 0078 (antes, mudar as limpezas para 'outro');
--   voltar melhoria_conferir ao de 0078.

ALTER TABLE melhoria DROP CONSTRAINT melhoria_tipo_check;
ALTER TABLE melhoria ADD CONSTRAINT melhoria_tipo_check
  CHECK (tipo IN ('curral', 'balanca', 'tronco', 'embarcadouro', 'cerca', 'bebedouro', 'cocho', 'galpao', 'aguada',
                  'limpeza_represa', 'outro'));

-- A represa que vai ser limpa (só na limpeza de represa; pode ficar em branco quando ela ainda não foi cadastrada)
ALTER TABLE melhoria ADD COLUMN represa_id uuid REFERENCES area (id);
ALTER TABLE melhoria ADD CONSTRAINT ck_melhoria_represa CHECK (represa_id IS NULL OR tipo = 'limpeza_represa');

-- A estrutura ligada é da mesma fazenda; a represa também, e é mesmo uma represa
CREATE OR REPLACE FUNCTION melhoria_conferir() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NEW.estrutura_id IS NOT NULL AND (TG_OP = 'INSERT' OR NEW.estrutura_id IS DISTINCT FROM OLD.estrutura_id)
     AND NOT EXISTS (SELECT 1 FROM estrutura e WHERE e.id = NEW.estrutura_id AND e.fazenda_id = NEW.fazenda_id) THEN
    RAISE EXCEPTION 'A estrutura da obra precisa ser da mesma fazenda' USING ERRCODE = 'check_violation';
  END IF;
  IF NEW.represa_id IS NOT NULL AND (TG_OP = 'INSERT' OR NEW.represa_id IS DISTINCT FROM OLD.represa_id)
     AND NOT EXISTS (SELECT 1 FROM area a WHERE a.id = NEW.represa_id AND a.fazenda_id = NEW.fazenda_id AND a.tipo = 'represa') THEN
    RAISE EXCEPTION 'A represa da obra precisa ser uma represa da mesma fazenda' USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
DROP TRIGGER tg_melhoria_conferir ON melhoria;
CREATE TRIGGER tg_melhoria_conferir BEFORE INSERT OR UPDATE OF estrutura_id, represa_id ON melhoria
  FOR EACH ROW EXECUTE FUNCTION melhoria_conferir();
