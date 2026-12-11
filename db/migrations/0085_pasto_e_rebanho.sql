-- Pasto e rebanho na seca: só acréscimos (nenhuma tabela ou coluna existente muda; quem não preencher nada continua
-- com os mesmos resultados de hoje).
--
-- 1. Parâmetros do pasto (parametro_pasto): o consumo do dia em % do peso vivo por categoria, o fator de uso do capim
--    por tipo de área, a gestação por espécie e a margem da faixa da estimativa. Cada um com a unidade, a faixa aceita,
--    o padrão, a fonte (nula: a preencher pelo responsável) e a marca de provisório. O valor em uso fica em
--    parametro_pasto_valor, com a fonte e a marca de provisório do valor novo, e com histórico (cada mudança é uma linha
--    nova; nada se edita nem se apaga). O banco recusa
--    valor fora da faixa. A unidade animal (450 kg) continua na configuração (Gado:KgPorUa) e a matéria seca da palma,
--    da silagem e do feno, no catálogo dos alimentos (ingrediente_catalogo): já eram configuráveis.
-- 2. Capim medido (area_forragem): quanto capim seco o técnico ou o produtor estimou num pasto, em kg por tarefa, numa
--    data. É o que o ajuste de lotação usa; pasto sem medida fica de fora da conta, com aviso. Errado sai com
--    cancelado_em; nunca se apaga.
-- 3. Detalhes do lote (lote_detalhe): a raça (opcional), a fase das fêmeas (prenhes, paridas, vazias) e os animais
--    marcados para descarte (improdutivos, no peso de abate). Uma linha por lote, corrigida no lugar; a soma não passa
--    da quantidade do lote no dia em que se grava (a venda pode baixar a quantidade depois: a tela avisa).
--    Raça e fase não mudam a conta do consumo.
-- 4. Famacha (famacha): a conferência da cor da mucosa do olho das cabras e ovelhas, quantos animais em cada nota (1 a 5),
--    com a data. Lançada por engano sai com cancelado_em.
-- 5. Água salobra (fazenda.agua_salobra): a fazenda tem água salobra ou dessalinizador. Só com a marca aparece a
--    sugestão da erva-sal.
--
-- Para desfazer: DROP TABLE famacha, lote_detalhe, area_forragem, parametro_pasto_valor, parametro_pasto;
--                ALTER TABLE fazenda DROP COLUMN agua_salobra;
--                DROP FUNCTION parametro_pasto_valor_conferir, parametro_pasto_imutavel, lote_detalhe_conferir,
--                famacha_conferir, area_forragem_conferir.

-- 1. Parâmetros do pasto ---------------------------------------------------------------------------------------------

CREATE TABLE parametro_pasto (
  chave       text    PRIMARY KEY CHECK (chave ~ '^[a-z][a-z0-9_]*$'),
  grupo       text    NOT NULL CHECK (grupo IN ('consumo', 'uso', 'gestacao', 'estimativa')),
  nome        text    NOT NULL CHECK (length(btrim(nome)) BETWEEN 3 AND 120),
  unidade     text    NOT NULL CHECK (length(btrim(unidade)) BETWEEN 1 AND 40),
  padrao      numeric NOT NULL,
  minimo      numeric NOT NULL,
  maximo      numeric NOT NULL,
  -- Nula: a fonte ainda não foi informada (o responsável preenche)
  fonte       text    CHECK (fonte IS NULL OR length(btrim(fonte)) BETWEEN 3 AND 300),
  provisorio  boolean NOT NULL DEFAULT true,
  ordem       integer NOT NULL,
  CHECK (minimo <= padrao AND padrao <= maximo)
);

CREATE TABLE parametro_pasto_valor (
  id          bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  chave       text        NOT NULL REFERENCES parametro_pasto (chave) ON DELETE RESTRICT,
  valor       numeric     NOT NULL,
  motivo      text        CHECK (motivo IS NULL OR length(btrim(motivo)) BETWEEN 1 AND 300),
  -- De onde veio o valor novo (nula: a preencher) e se ele ainda é provisório
  fonte       text        CHECK (fonte IS NULL OR length(btrim(fonte)) BETWEEN 3 AND 300),
  provisorio  boolean     NOT NULL DEFAULT true,
  usuario_id  uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em   timestamptz NOT NULL DEFAULT now()
);
-- O valor em uso é a linha mais nova de cada chave
CREATE INDEX ix_parametro_pasto_valor ON parametro_pasto_valor (chave, criado_em DESC, id DESC);

CREATE FUNCTION parametro_pasto_valor_conferir() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
  p parametro_pasto;
BEGIN
  SELECT * INTO p FROM parametro_pasto WHERE chave = NEW.chave;
  IF NEW.valor < p.minimo OR NEW.valor > p.maximo THEN
    RAISE EXCEPTION 'O valor % de % fica fora da faixa aceita (% a %)', NEW.valor, NEW.chave, p.minimo, p.maximo
      USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_parametro_pasto_valor_conferir BEFORE INSERT ON parametro_pasto_valor
  FOR EACH ROW EXECUTE FUNCTION parametro_pasto_valor_conferir();

CREATE FUNCTION parametro_pasto_imutavel() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  RAISE EXCEPTION 'O histórico dos parâmetros do pasto não se edita nem se apaga: grave um valor novo';
END $$;
CREATE TRIGGER tg_parametro_pasto_valor_imutavel BEFORE UPDATE OR DELETE ON parametro_pasto_valor
  FOR EACH ROW EXECUTE FUNCTION parametro_pasto_imutavel();

-- O catálogo. A mesma lista está em CatalogoParametrosPasto (Core); um teste confere as duas. Todos provisórios e sem
-- fonte: os números vieram do pedido do responsável e esperam a validação. A gestação do gado fica nos 285 dias que o
-- app já usava (ServicoReproducao).
INSERT INTO parametro_pasto (chave, grupo, nome, unidade, padrao, minimo, maximo, fonte, provisorio, ordem) VALUES
('consumo_pct_pv_bezerro',  'consumo', 'Consumo do dia: bezerros',  '% do peso vivo', 2.5, 0.5, 6, NULL, true, 10),
('consumo_pct_pv_garrote',  'consumo', 'Consumo do dia: garrotes',  '% do peso vivo', 2.5, 0.5, 6, NULL, true, 11),
('consumo_pct_pv_novilha',  'consumo', 'Consumo do dia: novilhas',  '% do peso vivo', 2.5, 0.5, 6, NULL, true, 12),
('consumo_pct_pv_vaca',     'consumo', 'Consumo do dia: vacas',     '% do peso vivo', 2.5, 0.5, 6, NULL, true, 13),
('consumo_pct_pv_boi',      'consumo', 'Consumo do dia: bois',      '% do peso vivo', 2.5, 0.5, 6, NULL, true, 14),
('consumo_pct_pv_touro',    'consumo', 'Consumo do dia: touros',    '% do peso vivo', 2.5, 0.5, 6, NULL, true, 15),
('consumo_pct_pv_cabrito',  'consumo', 'Consumo do dia: cabritos',  '% do peso vivo', 2.5, 0.5, 6, NULL, true, 16),
('consumo_pct_pv_cabra',    'consumo', 'Consumo do dia: cabras',    '% do peso vivo', 2.5, 0.5, 6, NULL, true, 17),
('consumo_pct_pv_bode',     'consumo', 'Consumo do dia: bodes',     '% do peso vivo', 2.5, 0.5, 6, NULL, true, 18),
('consumo_pct_pv_borrego',  'consumo', 'Consumo do dia: borregos',  '% do peso vivo', 2.5, 0.5, 6, NULL, true, 19),
('consumo_pct_pv_ovelha',   'consumo', 'Consumo do dia: ovelhas',   '% do peso vivo', 2.5, 0.5, 6, NULL, true, 20),
('consumo_pct_pv_carneiro', 'consumo', 'Consumo do dia: carneiros', '% do peso vivo', 2.5, 0.5, 6, NULL, true, 21),
('consumo_pct_pv_misto',    'consumo', 'Consumo do dia: misto',     '% do peso vivo', 2.5, 0.5, 6, NULL, true, 22),
('consumo_pct_pv_outro',    'consumo', 'Consumo do dia: outros',    '% do peso vivo', 2.5, 0.5, 6, NULL, true, 23),
('fator_uso_pasto',    'uso', 'Fator de uso do capim: pasto',    '% do capim', 50, 5, 100, NULL, true, 10),
('fator_uso_piquete',  'uso', 'Fator de uso do capim: piquete',  '% do capim', 50, 5, 100, NULL, true, 11),
('fator_uso_caatinga', 'uso', 'Fator de uso do capim: caatinga', '% do capim', 50, 5, 100, NULL, true, 12),
('gestacao_bovino',  'gestacao', 'Gestação: gado',    'dias', 285, 250, 320, NULL, true, 10),
('gestacao_caprino', 'gestacao', 'Gestação: cabras',  'dias', 150, 130, 170, NULL, true, 20),
('gestacao_ovino',   'gestacao', 'Gestação: ovelhas', 'dias', 150, 130, 170, NULL, true, 30),
('margem_estimativa_pct', 'estimativa', 'Margem da faixa da estimativa (para mais e para menos)', '%', 25, 0, 80, NULL, true, 10);

-- 2. Capim medido -----------------------------------------------------------------------------------------------------

CREATE TABLE area_forragem (
  id             bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  area_id        uuid        NOT NULL REFERENCES area (id) ON DELETE CASCADE,
  data           date        NOT NULL,
  -- Capim seco (sem a água) em pé, em kg por tarefa
  kg_seco_tarefa numeric(8, 1) NOT NULL CHECK (kg_seco_tarefa >= 0 AND kg_seco_tarefa <= 100000),
  observacao     text        CHECK (observacao IS NULL OR char_length(observacao) <= 300),
  usuario_id     uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em      timestamptz NOT NULL DEFAULT now(),
  envio          uuid,
  cancelado_em   timestamptz,
  cancelado_por  uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  CHECK ((cancelado_em IS NULL) = (cancelado_por IS NULL))
);
CREATE INDEX ix_area_forragem_area ON area_forragem (area_id, data DESC, id DESC) WHERE cancelado_em IS NULL;
CREATE UNIQUE INDEX ux_area_forragem_envio ON area_forragem (area_id, envio) WHERE envio IS NOT NULL;

-- Capim só em área com capim (a represa não tem)
CREATE FUNCTION area_forragem_conferir() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF EXISTS (SELECT 1 FROM area WHERE id = NEW.area_id AND tipo = 'represa') THEN
    RAISE EXCEPTION 'A represa não tem capim para medir' USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_area_forragem_conferir BEFORE INSERT ON area_forragem
  FOR EACH ROW EXECUTE FUNCTION area_forragem_conferir();

-- 3. Detalhes do lote -------------------------------------------------------------------------------------------------

CREATE TABLE lote_detalhe (
  lote_id        uuid        PRIMARY KEY REFERENCES lote (id) ON DELETE CASCADE,
  raca           text        CHECK (raca IS NULL OR raca IN ('sindi', 'guzera', 'girolando', 'santa_ines', 'morada_nova',
                                                            'anglo_nubiana', 'outra')),
  -- Fase das fêmeas (opcional; a soma não passa da quantidade do lote)
  prenhes        integer     CHECK (prenhes IS NULL OR prenhes >= 0),
  paridas        integer     CHECK (paridas IS NULL OR paridas >= 0),
  vazias         integer     CHECK (vazias IS NULL OR vazias >= 0),
  -- Marcados para descarte (opcional)
  improdutivos   integer     CHECK (improdutivos IS NULL OR improdutivos >= 0),
  peso_abate     integer     CHECK (peso_abate IS NULL OR peso_abate >= 0),
  atualizado_em  timestamptz NOT NULL DEFAULT now(),
  atualizado_por uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT
);

-- Ao gravar, as fases e o descarte não passam da quantidade do lote
CREATE FUNCTION lote_detalhe_conferir() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
  qtd integer;
BEGIN
  SELECT quantidade INTO qtd FROM lote WHERE id = NEW.lote_id;
  IF coalesce(NEW.prenhes, 0) + coalesce(NEW.paridas, 0) + coalesce(NEW.vazias, 0) > qtd THEN
    RAISE EXCEPTION 'Prenhes, paridas e vazias passam da quantidade do lote (%)', qtd USING ERRCODE = 'check_violation';
  END IF;
  IF coalesce(NEW.improdutivos, 0) + coalesce(NEW.peso_abate, 0) > qtd THEN
    RAISE EXCEPTION 'Os marcados para descarte passam da quantidade do lote (%)', qtd USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_lote_detalhe_conferir BEFORE INSERT OR UPDATE ON lote_detalhe
  FOR EACH ROW EXECUTE FUNCTION lote_detalhe_conferir();

-- 4. Famacha ----------------------------------------------------------------------------------------------------------

CREATE TABLE famacha (
  id             bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id     uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  lote_id        uuid        NOT NULL REFERENCES lote (id) ON DELETE CASCADE,
  data           date        NOT NULL,
  -- Quantos animais em cada nota (1: vermelho, sem anemia; 5: branco, anemia forte)
  nota1          integer     NOT NULL DEFAULT 0 CHECK (nota1 BETWEEN 0 AND 100000),
  nota2          integer     NOT NULL DEFAULT 0 CHECK (nota2 BETWEEN 0 AND 100000),
  nota3          integer     NOT NULL DEFAULT 0 CHECK (nota3 BETWEEN 0 AND 100000),
  nota4          integer     NOT NULL DEFAULT 0 CHECK (nota4 BETWEEN 0 AND 100000),
  nota5          integer     NOT NULL DEFAULT 0 CHECK (nota5 BETWEEN 0 AND 100000),
  observacao     text        CHECK (observacao IS NULL OR char_length(observacao) <= 300),
  usuario_id     uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em      timestamptz NOT NULL DEFAULT now(),
  envio          uuid,
  cancelado_em   timestamptz,
  cancelado_por  uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  CHECK (nota1 + nota2 + nota3 + nota4 + nota5 > 0),
  CHECK ((cancelado_em IS NULL) = (cancelado_por IS NULL))
);
CREATE INDEX ix_famacha_lote ON famacha (lote_id, data DESC, id DESC) WHERE cancelado_em IS NULL;
CREATE UNIQUE INDEX ux_famacha_envio ON famacha (fazenda_id, envio) WHERE envio IS NOT NULL;

-- O lote é da fazenda e é de cabras ou ovelhas
CREATE FUNCTION famacha_conferir() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM lote WHERE id = NEW.lote_id AND fazenda_id = NEW.fazenda_id
                   AND categoria IN ('cabrito', 'cabra', 'bode', 'borrego', 'ovelha', 'carneiro')) THEN
    RAISE EXCEPTION 'O lote % não é de cabras ou ovelhas da fazenda %', NEW.lote_id, NEW.fazenda_id USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_famacha_conferir BEFORE INSERT ON famacha
  FOR EACH ROW EXECUTE FUNCTION famacha_conferir();

-- 5. Água salobra -----------------------------------------------------------------------------------------------------

ALTER TABLE fazenda ADD COLUMN agua_salobra boolean NOT NULL DEFAULT false;
