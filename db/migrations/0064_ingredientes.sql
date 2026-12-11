-- Confinamento (etapa 3): os alimentos da dieta e o preço de cada um.
--
-- 1. Catálogo (ingrediente_catalogo): os alimentos da região com a composição média do documento "Gado Confinado no
--    Semiárido Nordestino — Base técnica para a aplicação" (o meio de cada faixa). O documento não traz fibra (FDN) nem
--    gordura (EE): esses vêm da literatura e ficam marcados a_validar, como os aproximados. A área técnica corrige no
--    lugar (atualizado_em/por); a correção não mexe nos alimentos que as fazendas já copiaram.
-- 2. Alimentos da fazenda (ingrediente): a cópia de um alimento do catálogo (codigo) ou um cadastrado pela fazenda,
--    com a composição do laudo do fornecedor ou da safra (laudo diz de onde vêm os números). Pode ligar a um produto do
--    estoque (produto_tipo e produto_nome, o mesmo par das compras), de onde sai o preço da compra mais recente. É um
--    lançamento: corrige-se no lugar com o antes e o depois no rastro (alteracao) e sai com a exclusão lógica.
-- 3. Preço (ingrediente_preco): o preço por kg como chega (matéria natural), com a data. Nada se edita: o preço errado
--    sai com a exclusão lógica. O preço em uso é o mais recente entre este e o da compra do produto ligado.
--
-- Para desfazer: DROP TABLE ingrediente_preco, ingrediente, ingrediente_catalogo; DROP FUNCTION ingrediente_conferir,
--                ingrediente_preco_conferir; voltar alteracao_registro_check (0052).

-- 1. Catálogo --------------------------------------------------------------------------------------------------------

CREATE TABLE ingrediente_catalogo (
  codigo          text          PRIMARY KEY CHECK (codigo ~ '^[a-z][a-z0-9_]*$'),
  nome            text          NOT NULL CHECK (length(btrim(nome)) BETWEEN 2 AND 60),
  -- palma; volumoso (com fibra: silagem, feno, capim); concentrado (grão, farelo, caroço); ureia; mineral (núcleo, sal)
  classe          text          NOT NULL CHECK (classe IN ('palma', 'volumoso', 'concentrado', 'ureia', 'mineral')),
  -- Alimento não usual (resíduo, subproduto): a Embrapa limita a 20% da ração
  nao_usual       boolean       NOT NULL DEFAULT false,
  -- Composição: % da matéria natural (ms_pct) e % da matéria seca (o resto). PB da ureia é o equivalente (~280%).
  ms_pct          numeric(5, 2) NOT NULL CHECK (ms_pct > 0 AND ms_pct <= 100),
  pb_pct          numeric(5, 2) NOT NULL CHECK (pb_pct BETWEEN 0 AND 300),
  ndt_pct         numeric(5, 2) NOT NULL CHECK (ndt_pct BETWEEN 0 AND 100),
  fdn_pct         numeric(5, 2) NOT NULL CHECK (fdn_pct BETWEEN 0 AND 100),
  ee_pct          numeric(5, 2) NOT NULL CHECK (ee_pct BETWEEN 0 AND 100),
  fonte           text          NOT NULL CHECK (length(btrim(fonte)) BETWEEN 3 AND 300),
  a_validar       boolean       NOT NULL,
  ordem           integer       NOT NULL,
  atualizado_em   timestamptz,
  atualizado_por  uuid          REFERENCES usuario (id) ON DELETE RESTRICT,
  CHECK ((atualizado_em IS NULL) = (atualizado_por IS NULL)),
  CHECK (classe <> 'ureia' OR pb_pct > 0)
);

INSERT INTO ingrediente_catalogo (codigo, nome, classe, ms_pct, pb_pct, ndt_pct, fdn_pct, ee_pct, fonte, a_validar, ordem) VALUES
('palma', 'Palma forrageira', 'palma', 11, 5, 65, 26, 2,
 'Documento (MS 10 a 12%, PB 4 a 6%, NDT 62 a 68%); FDN e EE: literatura (aprox.)', true, 10),
('silagem_sorgo', 'Silagem de sorgo', 'volumoso', 31, 7, 58.5, 55, 3,
 'Documento (MS 28 a 34%, PB 6 a 8%, NDT 55 a 62%); FDN e EE: literatura (aprox.)', true, 20),
('feno_buffel', 'Feno de capim buffel', 'volumoso', 87.5, 6.5, 51.5, 70, 1.5,
 'Documento (MS 85 a 90%, PB 5 a 8%, NDT 48 a 55%); FDN e EE: literatura (aprox.)', true, 30),
('milho_moido', 'Milho grão moído', 'concentrado', 88, 8.5, 86.5, 12, 4,
 'Documento (MS 88%, PB 8 a 9%, NDT 85 a 88%); FDN e EE: literatura (aprox.)', true, 40),
('sorgo_grao', 'Sorgo grão moído', 'concentrado', 88, 9.5, 80, 15, 3,
 'Documento (MS 88%, PB 9 a 10%, NDT 78 a 82%); FDN e EE: literatura (aprox.)', true, 50),
('farelo_soja', 'Farelo de soja', 'concentrado', 89, 46.5, 81, 14, 2,
 'Documento (MS 89%, PB 45 a 48%, NDT 80 a 82%); FDN e EE: literatura (aprox.)', true, 60),
('caroco_algodao', 'Caroço de algodão', 'concentrado', 90, 21.5, 87.5, 45, 19,
 'Documento (MS 90%, PB 20 a 23%, NDT 85 a 90%); FDN e EE: literatura (aprox.)', true, 70),
('ureia', 'Ureia pecuária', 'ureia', 99, 280, 0, 0, 0,
 'Documento (MS 99%, PB equivalente ~280%; sem energia nem fibra)', true, 80),
('mineral', 'Núcleo ou sal mineral', 'mineral', 98, 0, 0, 0, 0,
 'Conforme o fabricante: o documento não traz números (o laudo do saco vale mais)', true, 90);

-- 2. Alimentos da fazenda ----------------------------------------------------------------------------------------------

CREATE TABLE ingrediente (
  id              bigint        GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id      uuid          NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  -- De qual alimento do catálogo veio (nulo: cadastrado pela fazenda)
  codigo          text          REFERENCES ingrediente_catalogo (codigo) ON DELETE RESTRICT,
  nome            text          NOT NULL CHECK (length(btrim(nome)) BETWEEN 2 AND 60),
  classe          text          NOT NULL CHECK (classe IN ('palma', 'volumoso', 'concentrado', 'ureia', 'mineral')),
  nao_usual       boolean       NOT NULL DEFAULT false,
  ms_pct          numeric(5, 2) NOT NULL CHECK (ms_pct > 0 AND ms_pct <= 100),
  pb_pct          numeric(5, 2) NOT NULL CHECK (pb_pct BETWEEN 0 AND 300),
  ndt_pct         numeric(5, 2) NOT NULL CHECK (ndt_pct BETWEEN 0 AND 100),
  fdn_pct         numeric(5, 2) NOT NULL CHECK (fdn_pct BETWEEN 0 AND 100),
  ee_pct          numeric(5, 2) NOT NULL CHECK (ee_pct BETWEEN 0 AND 100),
  -- De onde vêm os números: "Laudo do laboratório X, safra 2026" (nulo: a tabela do catálogo)
  laudo           text          CHECK (laudo IS NULL OR length(btrim(laudo)) BETWEEN 1 AND 200),
  -- O produto do estoque que é este alimento (o preço da compra mais recente vem dele)
  produto_tipo    text          CHECK (produto_tipo IN ('sal_mineral', 'proteinado', 'proteico_energetico', 'racao', 'silagem', 'palma', 'feno', 'capineira', 'outro')),
  produto_nome    text          CHECK (produto_nome IS NULL OR length(btrim(produto_nome)) BETWEEN 1 AND 60),
  usuario_id      uuid          NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em       timestamptz   NOT NULL DEFAULT now(),
  atualizado_em   timestamptz,
  atualizado_por  uuid          REFERENCES usuario (id) ON DELETE RESTRICT,
  envio           uuid,
  cancelado_em    timestamptz,
  cancelado_por   uuid          REFERENCES usuario (id) ON DELETE RESTRICT,
  UNIQUE (id, fazenda_id),
  CHECK (produto_tipo IS NOT NULL OR produto_nome IS NULL),
  CHECK (classe <> 'ureia' OR pb_pct > 0),
  CHECK ((atualizado_em IS NULL) = (atualizado_por IS NULL)),
  CHECK ((cancelado_em IS NULL) = (cancelado_por IS NULL))
);
-- O nome não se repete entre os alimentos que valem da fazenda
CREATE UNIQUE INDEX ux_ingrediente_nome ON ingrediente (fazenda_id, lower(btrim(nome))) WHERE cancelado_em IS NULL;
-- Um produto do estoque é um alimento só
CREATE UNIQUE INDEX ux_ingrediente_produto ON ingrediente (fazenda_id, produto_tipo, lower(btrim(coalesce(produto_nome, ''))))
  WHERE cancelado_em IS NULL AND produto_tipo IS NOT NULL;
-- O mesmo formulário (reenvio) não cadastra duas vezes
CREATE UNIQUE INDEX ux_ingrediente_envio ON ingrediente (fazenda_id, envio) WHERE envio IS NOT NULL;
CREATE INDEX ix_ingrediente_fazenda ON ingrediente (fazenda_id) WHERE cancelado_em IS NULL;

-- A origem no catálogo não muda depois de cadastrado
CREATE FUNCTION ingrediente_conferir() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NEW.codigo IS DISTINCT FROM OLD.codigo THEN
    RAISE EXCEPTION 'O alimento não muda de origem no catálogo';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_ingrediente_conferir BEFORE UPDATE ON ingrediente FOR EACH ROW EXECUTE FUNCTION ingrediente_conferir();
-- Como os lançamentos: corrige-se com o rastro, exclui-se (cancelado_em), não se apaga (só junto com a fazenda)
CREATE TRIGGER tg_ingrediente_corrigir BEFORE UPDATE ON ingrediente FOR EACH ROW EXECUTE FUNCTION lancamento_antes_de_corrigir();
CREATE TRIGGER tg_ingrediente_rastro AFTER UPDATE ON ingrediente FOR EACH ROW EXECUTE FUNCTION lancamento_registrar_alteracao();
CREATE TRIGGER tg_ingrediente_nao_apaga BEFORE DELETE ON ingrediente FOR EACH ROW EXECUTE FUNCTION lancamento_nao_apaga();

ALTER TABLE alteracao DROP CONSTRAINT alteracao_registro_check;
ALTER TABLE alteracao ADD CONSTRAINT alteracao_registro_check
  CHECK (registro IN ('racao_compra', 'racao_contagem', 'racao_saida', 'custo_fixo', 'protocolo', 'despesa', 'leite_producao', 'leite_venda',
                      'ingrediente'));

-- 3. Preço ---------------------------------------------------------------------------------------------------------

CREATE TABLE ingrediente_preco (
  id              bigint         GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  ingrediente_id  bigint         NOT NULL,
  fazenda_id      uuid           NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  -- Reais por kg como chega (matéria natural)
  preco_kg        numeric(10, 4) NOT NULL CHECK (preco_kg > 0 AND preco_kg <= 1000),
  data            date           NOT NULL,
  usuario_id      uuid           NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em       timestamptz    NOT NULL DEFAULT now(),
  envio           uuid,
  cancelado_em    timestamptz,
  cancelado_por   uuid           REFERENCES usuario (id) ON DELETE RESTRICT,
  FOREIGN KEY (ingrediente_id, fazenda_id) REFERENCES ingrediente (id, fazenda_id) ON DELETE CASCADE,
  CHECK ((cancelado_em IS NULL) = (cancelado_por IS NULL))
);
CREATE UNIQUE INDEX ux_ingrediente_preco_envio ON ingrediente_preco (fazenda_id, envio) WHERE envio IS NOT NULL;
CREATE INDEX ix_ingrediente_preco ON ingrediente_preco (ingrediente_id, data DESC, id DESC) WHERE cancelado_em IS NULL;

-- Preço novo só de alimento que vale; o preço não se edita (só a exclusão lógica) nem se apaga (só junto com a fazenda)
CREATE FUNCTION ingrediente_preco_conferir() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'DELETE' THEN
    IF NOT EXISTS (SELECT 1 FROM fazenda WHERE id = OLD.fazenda_id) THEN RETURN OLD; END IF;
    RAISE EXCEPTION 'O preço não se apaga: use a exclusão (fica no histórico)';
  END IF;
  IF TG_OP = 'INSERT' THEN
    IF NOT EXISTS (SELECT 1 FROM ingrediente WHERE id = NEW.ingrediente_id AND cancelado_em IS NULL) THEN
      RAISE EXCEPTION 'O alimento % foi excluído', NEW.ingrediente_id USING ERRCODE = 'check_violation';
    END IF;
    RETURN NEW;
  END IF;
  IF OLD.cancelado_em IS NOT NULL OR NEW.cancelado_em IS NULL
     OR (to_jsonb(NEW) - 'cancelado_em' - 'cancelado_por') <> (to_jsonb(OLD) - 'cancelado_em' - 'cancelado_por') THEN
    RAISE EXCEPTION 'O preço só pode ser excluído, nunca editado';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_ingrediente_preco_conferir BEFORE INSERT OR UPDATE OR DELETE ON ingrediente_preco
  FOR EACH ROW EXECUTE FUNCTION ingrediente_preco_conferir();
