-- Autonomia da fazenda (Entrega 4): até quando a comida guardada e a água dão, sem chuva, com o rebanho de hoje.
--
-- 1. Feno entra como tipo de comida (compra, contagem, saída e "O que ele come"), ao lado de silagem e palma.
-- 2. Fontes de água que o satélite não vê são estruturas da manutenção (0028): cisterna e caixa d'água com quanto cabe
--    e o nível informado pelo produtor (com a data); poço e água encanada contam como fonte que não acaba.
-- 3. O lote bebe numa represa (lote.represa_id) ou numa dessas estruturas (lote.estrutura_agua_id), nunca nas duas.
-- 4. Cada autonomia mostrada na visão geral fica guardada (uma por dia), para comparar depois com o que aconteceu.
--
-- Para desfazer: DROP TABLE estimativa_autonomia; ALTER TABLE lote DROP COLUMN estrutura_agua_id; ALTER TABLE estrutura
-- DROP COLUMN capacidade_litros, nivel_pct, nivel_em; voltar os CHECK de tipo (sem 'feno' e sem 'agua_encanada').

ALTER TABLE racao_compra   DROP CONSTRAINT racao_compra_tipo_check;
ALTER TABLE racao_contagem DROP CONSTRAINT racao_contagem_tipo_check;
ALTER TABLE racao_saida    DROP CONSTRAINT racao_saida_tipo_check;
ALTER TABLE suplemento     DROP CONSTRAINT suplemento_tipo_check;
ALTER TABLE racao_compra   ADD CONSTRAINT racao_compra_tipo_check
  CHECK (tipo IN ('sal_mineral', 'proteinado', 'proteico_energetico', 'racao', 'silagem', 'palma', 'feno', 'outro'));
ALTER TABLE racao_contagem ADD CONSTRAINT racao_contagem_tipo_check
  CHECK (tipo IN ('sal_mineral', 'proteinado', 'proteico_energetico', 'racao', 'silagem', 'palma', 'feno', 'outro'));
ALTER TABLE racao_saida    ADD CONSTRAINT racao_saida_tipo_check
  CHECK (tipo IN ('sal_mineral', 'proteinado', 'proteico_energetico', 'racao', 'silagem', 'palma', 'feno', 'outro'));
ALTER TABLE suplemento     ADD CONSTRAINT suplemento_tipo_check
  CHECK (tipo IN ('sal_mineral', 'proteinado', 'proteico_energetico', 'racao', 'silagem', 'palma', 'feno', 'outro'));

-- ------------------------------------------------------------------ fontes de água entre as estruturas
ALTER TABLE estrutura DROP CONSTRAINT estrutura_tipo_check;
ALTER TABLE estrutura ADD CONSTRAINT estrutura_tipo_check
  CHECK (tipo IN ('cerca', 'porteira', 'bebedouro', 'bomba', 'poco', 'cocho', 'cisterna', 'caixa_dagua', 'agua_encanada', 'outro'));
ALTER TABLE estrutura ADD COLUMN capacidade_litros integer CHECK (capacidade_litros IS NULL OR capacidade_litros BETWEEN 100 AND 100000000);
ALTER TABLE estrutura ADD COLUMN nivel_pct smallint CHECK (nivel_pct IS NULL OR nivel_pct BETWEEN 0 AND 100);
ALTER TABLE estrutura ADD COLUMN nivel_em date;
ALTER TABLE estrutura ADD CONSTRAINT ck_estrutura_nivel CHECK ((nivel_pct IS NULL) = (nivel_em IS NULL));

ALTER TABLE lote ADD COLUMN estrutura_agua_id bigint REFERENCES estrutura (id) ON DELETE SET NULL;
ALTER TABLE lote ADD CONSTRAINT ck_lote_uma_fonte CHECK (represa_id IS NULL OR estrutura_agua_id IS NULL);

-- O lote só bebe numa fonte de água da mesma fazenda (cisterna, caixa d'água, poço ou água encanada)
CREATE FUNCTION lote_conferir_fonte_agua() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NEW.estrutura_agua_id IS NOT NULL AND NOT EXISTS (
    SELECT 1 FROM estrutura WHERE id = NEW.estrutura_agua_id AND fazenda_id = NEW.fazenda_id
      AND tipo IN ('cisterna', 'caixa_dagua', 'poco', 'agua_encanada') AND cancelado_em IS NULL
  ) THEN
    RAISE EXCEPTION 'A fonte de água % não é desta fazenda ou não é cisterna, caixa d''água, poço nem água encanada', NEW.estrutura_agua_id;
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_lote_fonte_agua BEFORE INSERT OR UPDATE OF estrutura_agua_id ON lote
  FOR EACH ROW EXECUTE FUNCTION lote_conferir_fonte_agua();

-- ------------------------------------------------------------------ estimativa_autonomia
-- Uma por dia e por fazenda: a faixa que a visão geral mostrou (nula = sem dado; ate nulo = não acaba)
CREATE TABLE estimativa_autonomia (
  fazenda_id     uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  data           date        NOT NULL,
  comida_de      date,
  comida_ate     date,
  comida_primeiro text,
  agua_de        date,
  agua_ate       date,
  agua_primeiro  text,
  gravado_em     timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (fazenda_id, data),
  CHECK (comida_ate IS NULL OR comida_de IS NULL OR comida_ate >= comida_de),
  CHECK (agua_ate IS NULL OR agua_de IS NULL OR agua_ate >= agua_de)
);
