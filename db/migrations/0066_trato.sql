-- Confinamento (etapa 5): a engorda em andamento e o trato do dia.
--
-- 1. Começar a engorda: o ciclo passa de planejado para andamento com o lote e o curral (o lote vai inteiro para o
--    curral, na mesma transação, pela aplicação). Grava quando e quem começou e o que já foi feito na entrada do lote
--    (checklist do documento: recepção, pesagem e identificação, vacinas, parasitas, castração, lote parelho). Um lote
--    está em uma engorda em andamento por vez.
-- 2. O trato do dia (trato + trato_item): a leitura do cocho antes do primeiro trato (nota de 0 = limpo a 4 = quase
--    não comeram), a nota das fezes (1 = aguada a 5 = seca), a sobra pesada (opcional), os doentes, o bebedouro, a fase
--    da dieta do dia e quanto foi de cada alimento para o lote (kg como chega). "fator" é a comida do dia sobre a do
--    plano (1 = o plano; a leitura do cocho sobe ou desce aos poucos). Um trato por ciclo por dia; corrige-se no lugar
--    (com a versão) e não se apaga; só se grava com a engorda em andamento, do dia da entrada em diante.
--
-- Para desfazer: DROP TABLE trato_item, trato; DROP FUNCTION trato_conferir, trato_item_conferir, ciclo_comecar_conferir;
--                ALTER TABLE ciclo_confinamento DROP COLUMN iniciado_em, iniciado_por, entrada_feito; DROP INDEX ux_ciclo_lote_andamento.

-- 1. Começar ---------------------------------------------------------------------------------------------------------

ALTER TABLE ciclo_confinamento
  ADD COLUMN iniciado_em   timestamptz,
  ADD COLUMN iniciado_por  uuid REFERENCES usuario (id) ON DELETE RESTRICT,
  ADD COLUMN entrada_feito text[] NOT NULL DEFAULT '{}'
    CHECK (entrada_feito <@ ARRAY['recepcao', 'pesagem', 'vacinas', 'parasitas', 'castracao', 'parelho']::text[]),
  ADD CONSTRAINT ck_ciclo_iniciado CHECK ((iniciado_em IS NULL) = (iniciado_por IS NULL)),
  ADD CONSTRAINT ck_ciclo_iniciado_status CHECK (status = 'planejado' OR iniciado_em IS NOT NULL);

-- O mesmo lote não está em duas engordas em andamento
CREATE UNIQUE INDEX ux_ciclo_lote_andamento ON ciclo_confinamento (lote_id)
  WHERE status = 'andamento' AND cancelado_em IS NULL AND lote_id IS NOT NULL;

-- Ao começar, o ciclo precisa do lote e do curral
CREATE FUNCTION ciclo_comecar_conferir() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NEW.status = 'andamento' AND OLD.status = 'planejado' AND (NEW.lote_id IS NULL OR NEW.curral_id IS NULL) THEN
    RAISE EXCEPTION 'A engorda só começa com o lote e o curral' USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_ciclo_comecar_conferir BEFORE UPDATE OF status ON ciclo_confinamento
  FOR EACH ROW EXECUTE FUNCTION ciclo_comecar_conferir();

-- 2. Trato do dia ------------------------------------------------------------------------------------------------------

CREATE TABLE trato (
  id               bigint        GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  ciclo_id         uuid          NOT NULL REFERENCES ciclo_confinamento (id) ON DELETE CASCADE,
  data             date          NOT NULL,
  fase             text          NOT NULL CHECK (fase IN ('recepcao', 'adaptacao1', 'adaptacao2', 'adaptacao3', 'terminacao')),
  -- As cabeças do lote no dia
  cabecas          integer       NOT NULL CHECK (cabecas BETWEEN 1 AND 100000),
  -- Leitura do cocho antes do primeiro trato: 0 limpo, 1 pouca sobra, 2 sobra fina em todo o cocho, 3 sobrou bastante, 4 quase não comeram
  cocho_nota       smallint      NOT NULL CHECK (cocho_nota BETWEEN 0 AND 4),
  -- Fezes: 1 aguada, 2 mole, 3 normal, 4 firme, 5 seca
  fezes_nota       smallint      NOT NULL CHECK (fezes_nota BETWEEN 1 AND 5),
  -- A sobra pesada do cocho (kg como estava), quando pesam
  sobra_kg         numeric(9, 1) CHECK (sobra_kg IS NULL OR sobra_kg BETWEEN 0 AND 1000000),
  doentes          integer       NOT NULL DEFAULT 0 CHECK (doentes BETWEEN 0 AND 100000),
  bebedouro_limpo  boolean       NOT NULL,
  -- A comida do dia sobre a do plano (matéria seca); 1 = o plano
  fator            numeric(5, 3) NOT NULL CHECK (fator BETWEEN 0.3 AND 2),
  -- Deu o que o app falou (falso: as quantidades foram digitadas)
  como_sugerido    boolean       NOT NULL,
  usuario_id       uuid          NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em        timestamptz   NOT NULL DEFAULT now(),
  atualizado_em    timestamptz,
  atualizado_por   uuid          REFERENCES usuario (id) ON DELETE RESTRICT,
  envio            uuid,
  CHECK ((atualizado_em IS NULL) = (atualizado_por IS NULL))
);
-- Um trato por dia em cada engorda
CREATE UNIQUE INDEX ux_trato_dia ON trato (ciclo_id, data);
-- O mesmo formulário (reenvio do celular que estava sem sinal) não grava duas vezes
CREATE UNIQUE INDEX ux_trato_envio ON trato (ciclo_id, envio) WHERE envio IS NOT NULL;

CREATE TABLE trato_item (
  trato_id        bigint        NOT NULL REFERENCES trato (id) ON DELETE CASCADE,
  -- O alimento não se apaga (exclusão lógica); só sai de vez junto com a fazenda, e leva o item
  ingrediente_id  bigint        NOT NULL REFERENCES ingrediente (id) ON DELETE CASCADE,
  -- Quanto foi para o lote no dia (kg como chega)
  kg_mn_lote      numeric(10, 1) NOT NULL CHECK (kg_mn_lote BETWEEN 0 AND 10000000),
  PRIMARY KEY (trato_id, ingrediente_id)
);
CREATE INDEX ix_trato_item_ingrediente ON trato_item (ingrediente_id);

-- Só com a engorda em andamento e do dia da entrada em diante; não muda de engorda nem de dia; não se apaga (só com a
-- fazenda apagada de vez, que leva a engorda)
CREATE FUNCTION trato_conferir() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'DELETE' THEN
    IF EXISTS (SELECT 1 FROM ciclo_confinamento c JOIN fazenda f ON f.id = c.fazenda_id WHERE c.id = OLD.ciclo_id) THEN
      RAISE EXCEPTION 'O trato não se apaga: corrija no lugar';
    END IF;
    RETURN OLD;
  END IF;
  IF TG_OP = 'UPDATE' AND (NEW.ciclo_id <> OLD.ciclo_id OR NEW.data <> OLD.data) THEN
    RAISE EXCEPTION 'O trato não muda de engorda nem de dia';
  END IF;
  IF NOT EXISTS (SELECT 1 FROM ciclo_confinamento
                 WHERE id = NEW.ciclo_id AND status = 'andamento' AND cancelado_em IS NULL AND NEW.data >= data_entrada) THEN
    RAISE EXCEPTION 'O trato só se grava com a engorda em andamento, do dia da entrada em diante' USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_trato_conferir BEFORE INSERT OR UPDATE OR DELETE ON trato FOR EACH ROW EXECUTE FUNCTION trato_conferir();

-- O alimento é da fazenda da engorda
CREATE FUNCTION trato_item_conferir() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM trato t JOIN ciclo_confinamento c ON c.id = t.ciclo_id JOIN ingrediente i ON i.fazenda_id = c.fazenda_id
                 WHERE t.id = NEW.trato_id AND i.id = NEW.ingrediente_id) THEN
    RAISE EXCEPTION 'O alimento % não é da fazenda da engorda', NEW.ingrediente_id USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_trato_item_conferir BEFORE INSERT OR UPDATE ON trato_item FOR EACH ROW EXECUTE FUNCTION trato_item_conferir();
