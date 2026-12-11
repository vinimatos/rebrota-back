-- Desfazer e refazer a divisão de área. Desfazer: a área original volta a ficar ativa, as duas partes são
-- desativadas (nada é apagado: leituras, retornos e histórico ficam) e os lotes que estavam nelas voltam para a
-- original, com o registro da mudança. Refazer ("mudar a linha") é desfazer e dividir de novo na mesma transação.
-- Os nomes das partes desfeitas ficam livres para a nova divisão.

ALTER TABLE divisao_area
  ADD COLUMN desfeita_em   timestamptz,
  -- O dia no fuso da fazenda (o "hoje" da aplicação), para a linha do tempo
  ADD COLUMN desfeita_data date,
  ADD COLUMN desfeita_por  uuid REFERENCES usuario (id) ON DELETE RESTRICT,
  ADD CONSTRAINT ck_divisao_desfeita CHECK ((desfeita_em IS NULL) = (desfeita_data IS NULL) AND (desfeita_em IS NULL) = (desfeita_por IS NULL));

-- A mesma área pode ser dividida de novo depois de desfeita: só uma divisão valendo por área
ALTER TABLE divisao_area DROP CONSTRAINT divisao_area_area_original_id_key;
CREATE UNIQUE INDEX ux_divisao_original_valendo ON divisao_area (area_original_id) WHERE desfeita_em IS NULL;

-- Nome repetido só é proibido entre as áreas ativas (o nome da parte desfeita volta a poder ser usado).
-- O nome original continua único em todas: é por ele que o KML acha a área.
DROP INDEX ux_area_nome;
CREATE UNIQUE INDEX ux_area_nome ON area (fazenda_id, lower(nome)) WHERE ativa;

-- O registro da divisão não se apaga nem se edita: aceita a aprovação (uma vez, enquanto valer) e o desfazer (uma vez)
CREATE OR REPLACE FUNCTION divisao_so_aprovar() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'DELETE' THEN
    RAISE EXCEPTION 'O registro da divisão não pode ser apagado';
  END IF;
  IF NEW.fazenda_id <> OLD.fazenda_id OR NEW.area_original_id <> OLD.area_original_id
     OR NEW.area_a_id <> OLD.area_a_id OR NEW.area_b_id <> OLD.area_b_id
     OR NOT ST_Equals(NEW.linha, OLD.linha) OR NEW.data <> OLD.data OR NEW.usuario_id <> OLD.usuario_id THEN
    RAISE EXCEPTION 'O registro da divisão não pode ser editado';
  END IF;
  IF (NEW.aprovada_em, NEW.aprovada_por, NEW.aprovacao_automatica, NEW.processamento_id)
       IS DISTINCT FROM (OLD.aprovada_em, OLD.aprovada_por, OLD.aprovacao_automatica, OLD.processamento_id)
     AND (OLD.aprovada_em IS NOT NULL OR OLD.desfeita_em IS NOT NULL) THEN
    RAISE EXCEPTION 'A divisão só pode ser aprovada uma vez, enquanto vale';
  END IF;
  IF (NEW.desfeita_em, NEW.desfeita_data, NEW.desfeita_por) IS DISTINCT FROM (OLD.desfeita_em, OLD.desfeita_data, OLD.desfeita_por)
     AND OLD.desfeita_em IS NOT NULL THEN
    RAISE EXCEPTION 'A divisão só pode ser desfeita uma vez';
  END IF;
  RETURN NEW;
END $$;
