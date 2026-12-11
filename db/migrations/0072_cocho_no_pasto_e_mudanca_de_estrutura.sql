-- Manutenção (etapa 2 da quantidade):
-- 1. Cocho por cabeça no pasto: os metros de cocho em uso de cada pasto (0071) contra o gado que está lá. O espaço por
--    cabeça depende do que vai no cocho (o que os lotes do pasto comem): três parâmetros novos no catálogo, aproximados
--    (o zootecnista confere). O de 70 cm do curral do confinamento continua só para o curral.
-- 2. Quantos o problema ou o reparo pegou ("3 dos 34 rachados"): opcional; os do problema em aberto saem da conta do
--    cocho em uso.
-- 3. Levar parte de um grupo para outro pasto (juntando com um grupo de lá ou começando um): cada mudança fica guardada,
--    com quantos, de onde, para onde e quem; não se edita nem se apaga. O mesmo envio não grava duas vezes (sem sinal).
--
-- Para desfazer: DROP TABLE estrutura_mudanca; DROP FUNCTION estrutura_mudanca_imutavel;
--                ALTER TABLE ocorrencia_estrutura DROP COLUMN quantidade;
--                DELETE FROM parametro_confinamento WHERE chave LIKE 'cocho_pasto_%' (sem valores gravados para elas).

-- 1. Parâmetros (a mesma lista está em CatalogoParametros) --------------------------------------------------------------
INSERT INTO parametro_confinamento (chave, grupo, nome, unidade, padrao, minimo, maximo, fonte, a_validar, ordem) VALUES
('cocho_pasto_sal_cm', 'instalacoes', 'Cocho por cabeça no pasto: sal mineral', 'cm/cabeça', 5, 2, 30,
 'Literatura técnica (3 a 6 cm por cabeça no cocho de sal; aprox.)', true, 31),
('cocho_pasto_proteinado_cm', 'instalacoes', 'Cocho por cabeça no pasto: proteinado', 'cm/cabeça', 15, 5, 60,
 'Literatura técnica (10 a 20 cm no proteinado de baixo consumo; aprox.)', true, 32),
('cocho_pasto_racao_cm', 'instalacoes', 'Cocho por cabeça no pasto: ração, proteico-energético ou volumoso', 'cm/cabeça', 40, 10, 100,
 'Literatura técnica (30 a 50 cm quando o lote todo come junto; aprox.)', true, 33);

-- 2. Quantos o problema ou o reparo pegou -----------------------------------------------------------------------------
ALTER TABLE ocorrencia_estrutura ADD COLUMN quantidade integer CHECK (quantidade IS NULL OR quantidade BETWEEN 1 AND 9999);

-- 3. Mudanças de pasto -----------------------------------------------------------------------------------------------
CREATE TABLE estrutura_mudanca (
  id                 bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id         uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  -- De qual grupo saíram e para qual foram (o mesmo, quando o grupo todo mudou de pasto)
  de_estrutura_id    bigint      NOT NULL REFERENCES estrutura (id) ON DELETE CASCADE,
  para_estrutura_id  bigint      NOT NULL REFERENCES estrutura (id) ON DELETE CASCADE,
  -- O pasto de antes e o de depois, como eram no dia (a estrutura pode mudar de novo)
  de_area_id         uuid        REFERENCES area (id) ON DELETE SET NULL,
  para_area_id       uuid        REFERENCES area (id) ON DELETE SET NULL,
  quantidade         integer     NOT NULL CHECK (quantidade BETWEEN 1 AND 9999),
  data               date        NOT NULL,
  usuario_id         uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em          timestamptz NOT NULL DEFAULT now(),
  envio              uuid
);
CREATE UNIQUE INDEX ux_estrutura_mudanca_envio ON estrutura_mudanca (fazenda_id, envio) WHERE envio IS NOT NULL;
CREATE INDEX ix_estrutura_mudanca_de ON estrutura_mudanca (de_estrutura_id);
CREATE INDEX ix_estrutura_mudanca_para ON estrutura_mudanca (para_estrutura_id);

-- Não se edita nem se apaga (só some junto com a fazenda ou a estrutura, no apagar de vez)
CREATE FUNCTION estrutura_mudanca_imutavel() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'DELETE' AND (NOT EXISTS (SELECT 1 FROM fazenda WHERE id = OLD.fazenda_id)
      OR NOT EXISTS (SELECT 1 FROM estrutura WHERE id = OLD.de_estrutura_id)
      OR NOT EXISTS (SELECT 1 FROM estrutura WHERE id = OLD.para_estrutura_id)) THEN
    RETURN OLD;
  END IF;
  RAISE EXCEPTION 'A mudança de pasto da estrutura não se edita nem se apaga';
END $$;
CREATE TRIGGER tg_estrutura_mudanca_imutavel BEFORE UPDATE OR DELETE ON estrutura_mudanca
  FOR EACH ROW EXECUTE FUNCTION estrutura_mudanca_imutavel();
