-- "O que ele come" informado pelo lote todo e a compra de ração em sacos, como o produtor fala ("dou 1 saco de 30 kg
-- por dia para os 64 bezerros", "comprei 52 sacos").
--
-- 1. suplemento.kg_dia_lote: quanto o lote todo come por dia, quando foi informado assim (nulo: por animal). Fica fixo
--    se o lote muda de tamanho (o produtor continua dando o mesmo saco); kg_dia_por_animal guarda a conta do dia em que
--    foi lançado, para as telas que pensam por animal. kg_saco: o peso do saco, quando foi informado em sacos (só pelo
--    lote). Como o resto do registro, só se encerra: nunca se edita.
-- 2. racao_compra.kg_saco: o peso do saco da compra em sacos (kg continua sendo o total). Entra no rastro das correções.
--
-- Para desfazer: ALTER TABLE suplemento DROP COLUMN kg_dia_lote, DROP COLUMN kg_saco; ALTER TABLE racao_compra DROP COLUMN
-- kg_saco; e voltar suplemento_so_fechar() de 0021.

ALTER TABLE suplemento
  ADD COLUMN kg_dia_lote numeric(12, 3) CHECK (kg_dia_lote > 0 AND kg_dia_lote <= 1000000),
  ADD COLUMN kg_saco     numeric(8, 2)  CHECK (kg_saco > 0 AND kg_saco <= 2000),
  ADD CONSTRAINT ck_suplemento_saco_pelo_lote CHECK (kg_saco IS NULL OR kg_dia_lote IS NOT NULL);

ALTER TABLE racao_compra
  ADD COLUMN kg_saco numeric(8, 2) CHECK (kg_saco > 0 AND kg_saco <= 2000);

-- O registro do que o lote come continua só podendo ser encerrado: agora também sem mudar o jeito informado
CREATE OR REPLACE FUNCTION suplemento_so_fechar() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'DELETE' THEN
    IF apagando_o_lote(OLD.lote_id) THEN RETURN OLD; END IF;
    RAISE EXCEPTION 'O registro do que o lote come não pode ser apagado';
  END IF;
  IF OLD.ate IS NOT NULL OR NEW.ate IS NULL
     OR NEW.lote_id <> OLD.lote_id OR NEW.tipo <> OLD.tipo OR NEW.nome IS DISTINCT FROM OLD.nome
     OR NEW.kg_dia_por_animal <> OLD.kg_dia_por_animal OR NEW.preco_kg IS DISTINCT FROM OLD.preco_kg OR NEW.desde <> OLD.desde
     OR NEW.protocolo_id IS DISTINCT FROM OLD.protocolo_id
     OR NEW.kg_dia_lote IS DISTINCT FROM OLD.kg_dia_lote OR NEW.kg_saco IS DISTINCT FROM OLD.kg_saco THEN
    RAISE EXCEPTION 'O registro do que o lote come só pode ser encerrado, nunca editado';
  END IF;
  RETURN NEW;
END $$;
