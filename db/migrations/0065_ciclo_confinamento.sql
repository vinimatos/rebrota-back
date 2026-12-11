-- Confinamento (etapa 4): a engorda planejada (ciclo) e a dieta de cada fase.
--
-- 1. O ciclo (ciclo_confinamento): o lote (opcional), o curral, a modalidade, a categoria de venda (que dá o preço da
--    arroba), as cabeças, o peso e o dia de entrada, o ganho planejado (média do ciclo inteiro) e o objetivo: peso-alvo
--    ou dia de saída, um dos dois. Consumo, reposição e diária são opcionais (sem eles valem o parâmetro, a cotação do
--    boi magro e a conta da dieta). Nesta etapa o ciclo nasce planejado; o status só anda para a frente (planejado →
--    andamento → encerrado). Corrige-se no lugar enquanto planejado e sai com a exclusão lógica (cancelado_em).
-- 2. A dieta (dieta + dieta_item): uma linha por fase (recepção, adaptação 1 a 3 e a dieta final, que não tem dias
--    porque vai até a saída) com os alimentos da fazenda e a parte de cada um (% da matéria seca). As partes de cada
--    fase fecham 100% (conferido no fim da transação) e a fase não fica vazia. A dieta só muda com o ciclo planejado.
-- 3. O alimento que está na dieta de um ciclo que vale (planejado ou em andamento) não sai.
--
-- Para desfazer: DROP TABLE dieta_item, dieta, ciclo_confinamento; DROP FUNCTION ciclo_confinamento_conferir,
--                dieta_conferir, dieta_item_conferir, dieta_conferir_soma, ingrediente_em_uso.

-- 1. Ciclo -----------------------------------------------------------------------------------------------------------

CREATE TABLE ciclo_confinamento (
  id               uuid          PRIMARY KEY DEFAULT gen_random_uuid(),
  fazenda_id       uuid          NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  nome             text          NOT NULL CHECK (length(btrim(nome)) BETWEEN 1 AND 60),
  lote_id          uuid          REFERENCES lote (id) ON DELETE SET NULL,
  curral_id        uuid          REFERENCES curral (id) ON DELETE SET NULL,
  modalidade       text          NOT NULL CHECK (modalidade IN ('terminacao', 'seca', 'semiconfinamento', 'manutencao')),
  -- O preço da arroba na saída (cotação dessa categoria)
  categoria_venda  text          NOT NULL CHECK (categoria_venda IN ('boi_gordo', 'vaca_gorda', 'novilha_gorda')),
  cabecas          integer       NOT NULL CHECK (cabecas BETWEEN 1 AND 100000),
  -- Peso médio de entrada (kg de peso vivo)
  peso_entrada_kg  numeric(6, 1) NOT NULL CHECK (peso_entrada_kg BETWEEN 100 AND 1000),
  data_entrada     date          NOT NULL,
  -- Ganho médio diário planejado (kg/dia), média do ciclo inteiro
  gmd_kg           numeric(4, 2) NOT NULL CHECK (gmd_kg BETWEEN 0 AND 3),
  -- O objetivo: peso-alvo ou dia de saída, um dos dois
  peso_alvo_kg     numeric(6, 1) CHECK (peso_alvo_kg IS NULL OR peso_alvo_kg BETWEEN 100 AND 1000),
  data_saida       date,
  -- Consumo de matéria seca no cocho (% do peso vivo); nulo: o parâmetro cms_pct_pv
  consumo_pct_pv   numeric(4, 2) CHECK (consumo_pct_pv IS NULL OR consumo_pct_pv BETWEEN 0.1 AND 5),
  -- Quanto custa (ou valeria) cada cabeça na entrada; nulo: a cotação do boi magro
  reposicao_reais  numeric(10, 2) CHECK (reposicao_reais IS NULL OR reposicao_reais BETWEEN 0 AND 100000),
  -- A diária por cabeça (comida e o resto); nula: a conta da dieta
  diaria_reais     numeric(8, 2) CHECK (diaria_reais IS NULL OR diaria_reais BETWEEN 0 AND 1000),
  -- A praça da cotação; nula: a mais nova de qualquer praça
  praca            text          CHECK (praca IS NULL OR length(btrim(praca)) BETWEEN 2 AND 80),
  status           text          NOT NULL DEFAULT 'planejado' CHECK (status IN ('planejado', 'andamento', 'encerrado')),
  usuario_id       uuid          NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em        timestamptz   NOT NULL DEFAULT now(),
  atualizado_em    timestamptz,
  atualizado_por   uuid          REFERENCES usuario (id) ON DELETE RESTRICT,
  envio            uuid,
  cancelado_em     timestamptz,
  cancelado_por    uuid          REFERENCES usuario (id) ON DELETE RESTRICT,
  CHECK ((peso_alvo_kg IS NULL) <> (data_saida IS NULL)),
  CHECK (peso_alvo_kg IS NULL OR (peso_alvo_kg > peso_entrada_kg AND gmd_kg > 0)),
  CHECK (data_saida IS NULL OR data_saida > data_entrada),
  CHECK ((atualizado_em IS NULL) = (atualizado_por IS NULL)),
  CHECK ((cancelado_em IS NULL) = (cancelado_por IS NULL))
);
-- O nome não se repete entre os ciclos que valem da fazenda
CREATE UNIQUE INDEX ux_ciclo_nome ON ciclo_confinamento (fazenda_id, lower(btrim(nome))) WHERE cancelado_em IS NULL;
-- O mesmo formulário (reenvio) não cadastra duas vezes
CREATE UNIQUE INDEX ux_ciclo_envio ON ciclo_confinamento (fazenda_id, envio) WHERE envio IS NOT NULL;
CREATE INDEX ix_ciclo_fazenda ON ciclo_confinamento (fazenda_id, data_entrada DESC) WHERE cancelado_em IS NULL;

-- Lote e curral da mesma fazenda (conferidos quando chegam ou mudam); não muda de fazenda; o status só anda para a
-- frente; o excluído não volta nem se corrige
CREATE FUNCTION ciclo_confinamento_conferir() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'UPDATE' THEN
    IF OLD.cancelado_em IS NOT NULL THEN
      RAISE EXCEPTION 'O ciclo excluído não se corrige';
    END IF;
    IF NEW.fazenda_id <> OLD.fazenda_id THEN
      RAISE EXCEPTION 'O ciclo não muda de fazenda';
    END IF;
    IF array_position(ARRAY['planejado', 'andamento', 'encerrado'], NEW.status)
       < array_position(ARRAY['planejado', 'andamento', 'encerrado'], OLD.status) THEN
      RAISE EXCEPTION 'O ciclo não volta de % para %', OLD.status, NEW.status USING ERRCODE = 'check_violation';
    END IF;
  END IF;
  IF NEW.lote_id IS NOT NULL AND (TG_OP = 'INSERT' OR NEW.lote_id IS DISTINCT FROM OLD.lote_id) AND NOT EXISTS (
       SELECT 1 FROM lote WHERE id = NEW.lote_id AND fazenda_id = NEW.fazenda_id AND ativo) THEN
    RAISE EXCEPTION 'O lote % não é desta fazenda ou não está ativo', NEW.lote_id USING ERRCODE = 'check_violation';
  END IF;
  IF NEW.curral_id IS NOT NULL AND (TG_OP = 'INSERT' OR NEW.curral_id IS DISTINCT FROM OLD.curral_id) AND NOT EXISTS (
       SELECT 1 FROM curral WHERE id = NEW.curral_id AND fazenda_id = NEW.fazenda_id AND cancelado_em IS NULL) THEN
    RAISE EXCEPTION 'O curral % não é desta fazenda ou foi excluído', NEW.curral_id USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_ciclo_confinamento_conferir BEFORE INSERT OR UPDATE ON ciclo_confinamento
  FOR EACH ROW EXECUTE FUNCTION ciclo_confinamento_conferir();

-- 2. Dieta ----------------------------------------------------------------------------------------------------------

CREATE TABLE dieta (
  id        bigint   GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  ciclo_id  uuid     NOT NULL REFERENCES ciclo_confinamento (id) ON DELETE CASCADE,
  fase      text     NOT NULL CHECK (fase IN ('recepcao', 'adaptacao1', 'adaptacao2', 'adaptacao3', 'terminacao')),
  -- Dias da fase; a dieta final (terminacao) vai até a saída
  dias      smallint CHECK (dias IS NULL OR dias BETWEEN 1 AND 60),
  CHECK ((fase = 'terminacao') = (dias IS NULL)),
  UNIQUE (ciclo_id, fase)
);

CREATE TABLE dieta_item (
  dieta_id        bigint        NOT NULL REFERENCES dieta (id) ON DELETE CASCADE,
  -- O alimento não se apaga (exclusão lógica); só sai de vez junto com a fazenda, e leva o item
  ingrediente_id  bigint        NOT NULL REFERENCES ingrediente (id) ON DELETE CASCADE,
  -- Parte do alimento na matéria seca da fase (%)
  pct_ms          numeric(6, 3) NOT NULL CHECK (pct_ms > 0 AND pct_ms <= 100),
  PRIMARY KEY (dieta_id, ingrediente_id)
);
CREATE INDEX ix_dieta_item_ingrediente ON dieta_item (ingrediente_id);

-- A dieta só muda com o ciclo planejado (a fazenda apagada de vez leva o ciclo e a dieta, em qualquer status)
CREATE FUNCTION dieta_conferir() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
  ciclo uuid := CASE WHEN TG_OP = 'DELETE' THEN OLD.ciclo_id ELSE NEW.ciclo_id END;
BEGIN
  IF TG_OP = 'UPDATE' AND NEW.ciclo_id <> OLD.ciclo_id THEN
    RAISE EXCEPTION 'A dieta não muda de ciclo';
  END IF;
  IF EXISTS (SELECT 1 FROM ciclo_confinamento c JOIN fazenda f ON f.id = c.fazenda_id
             WHERE c.id = ciclo AND (c.status <> 'planejado' OR c.cancelado_em IS NOT NULL)) THEN
    RAISE EXCEPTION 'A dieta só muda com o ciclo planejado' USING ERRCODE = 'check_violation';
  END IF;
  RETURN CASE WHEN TG_OP = 'DELETE' THEN OLD ELSE NEW END;
END $$;
CREATE TRIGGER tg_dieta_conferir BEFORE INSERT OR UPDATE OR DELETE ON dieta FOR EACH ROW EXECUTE FUNCTION dieta_conferir();

-- O alimento é da fazenda do ciclo e vale (quando entra); a dieta só muda com o ciclo planejado
CREATE FUNCTION dieta_item_conferir() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
  item dieta_item := CASE WHEN TG_OP = 'DELETE' THEN OLD ELSE NEW END;
BEGIN
  IF EXISTS (SELECT 1 FROM dieta d JOIN ciclo_confinamento c ON c.id = d.ciclo_id JOIN fazenda f ON f.id = c.fazenda_id
             WHERE d.id = item.dieta_id AND (c.status <> 'planejado' OR c.cancelado_em IS NOT NULL)) THEN
    RAISE EXCEPTION 'A dieta só muda com o ciclo planejado' USING ERRCODE = 'check_violation';
  END IF;
  IF TG_OP <> 'DELETE' AND (TG_OP = 'INSERT' OR NEW.ingrediente_id <> OLD.ingrediente_id) AND NOT EXISTS (
       SELECT 1 FROM dieta d JOIN ciclo_confinamento c ON c.id = d.ciclo_id
       JOIN ingrediente i ON i.fazenda_id = c.fazenda_id AND i.id = NEW.ingrediente_id AND i.cancelado_em IS NULL
       WHERE d.id = NEW.dieta_id) THEN
    RAISE EXCEPTION 'O alimento % não é da fazenda do ciclo ou foi excluído', NEW.ingrediente_id USING ERRCODE = 'check_violation';
  END IF;
  RETURN item;
END $$;
CREATE TRIGGER tg_dieta_item_conferir BEFORE INSERT OR UPDATE OR DELETE ON dieta_item
  FOR EACH ROW EXECUTE FUNCTION dieta_item_conferir();

-- No fim da transação: cada fase que ficou tem alimento e as partes fecham 100% (folga de 0,1 do arredondamento)
CREATE FUNCTION dieta_conferir_soma() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
  alvo bigint;
  soma numeric;
BEGIN
  -- Em IFs separados: a dieta não tem dieta_id, o item não tem id
  IF TG_TABLE_NAME = 'dieta' THEN
    alvo := NEW.id;
  ELSIF TG_OP = 'DELETE' THEN
    alvo := OLD.dieta_id;
  ELSE
    alvo := NEW.dieta_id;
  END IF;
  IF NOT EXISTS (SELECT 1 FROM dieta WHERE id = alvo) THEN RETURN NULL; END IF;
  SELECT sum(pct_ms) INTO soma FROM dieta_item WHERE dieta_id = alvo;
  IF soma IS NULL THEN
    RAISE EXCEPTION 'A fase % da dieta ficou sem alimento', alvo USING ERRCODE = 'check_violation';
  END IF;
  IF abs(soma - 100) > 0.1 THEN
    RAISE EXCEPTION 'As partes da fase % da dieta somam %: precisam fechar 100%%', alvo, soma || '%' USING ERRCODE = 'check_violation';
  END IF;
  RETURN NULL;
END $$;
CREATE CONSTRAINT TRIGGER tg_dieta_soma AFTER INSERT ON dieta DEFERRABLE INITIALLY DEFERRED
  FOR EACH ROW EXECUTE FUNCTION dieta_conferir_soma();
CREATE CONSTRAINT TRIGGER tg_dieta_item_soma AFTER INSERT OR UPDATE OR DELETE ON dieta_item DEFERRABLE INITIALLY DEFERRED
  FOR EACH ROW EXECUTE FUNCTION dieta_conferir_soma();

-- 3. O alimento numa dieta que vale não sai ---------------------------------------------------------------------------

CREATE FUNCTION ingrediente_em_uso() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NEW.cancelado_em IS NOT NULL AND OLD.cancelado_em IS NULL AND EXISTS (
       SELECT 1 FROM dieta_item di JOIN dieta d ON d.id = di.dieta_id JOIN ciclo_confinamento c ON c.id = d.ciclo_id
       WHERE di.ingrediente_id = NEW.id AND c.cancelado_em IS NULL AND c.status <> 'encerrado') THEN
    RAISE EXCEPTION 'O alimento está em uso na dieta de um ciclo' USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_ingrediente_em_uso BEFORE UPDATE ON ingrediente FOR EACH ROW EXECUTE FUNCTION ingrediente_em_uso();
