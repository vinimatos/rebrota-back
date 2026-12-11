-- Rebrota: estrutura inicial (as oito tabelas do MVP).
-- Quem grava cada tabela:
--   .NET    → usuario, fazenda, area, retorno_campo
--   Python  → imagem, leitura, faixa_normal
--   os dois → processamento (o .NET pede, o job executa)
-- Geometria em SIRGAS 2000 (EPSG:4674). Área em tarefas = m² / 4356 (tarefa baiana), calculada aqui no banco.
-- Valores de enum gravados em minúsculas, que é como o script Python também grava.

CREATE EXTENSION IF NOT EXISTS postgis;

-- Área de um polígono em tarefas, sobre o elipsoide (geography), com uma casa decimal
CREATE FUNCTION area_em_tarefas(g geometry) RETURNS numeric
LANGUAGE sql IMMUTABLE STRICT AS
$$ SELECT round((ST_Area(g::geography) / 4356.0)::numeric, 1) $$;

-- ------------------------------------------------------------------ usuario (.NET)
CREATE TABLE usuario (
  id                uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
  nome              text        NOT NULL CHECK (length(btrim(nome)) >= 2),
  -- Celular só com dígitos (DDD + número) ou e-mail em minúsculas
  login             text        NOT NULL CHECK (login = btrim(login) AND login <> ''),
  senha_hash        text        NOT NULL,
  perfil            text        NOT NULL CHECK (perfil IN ('produtor', 'admin')),
  ativo             boolean     NOT NULL DEFAULT true,
  -- Muda quando a senha é trocada ou o acesso desativado: derruba as sessões abertas
  carimbo           uuid        NOT NULL DEFAULT gen_random_uuid(),
  trocar_senha      boolean     NOT NULL DEFAULT false,
  falhas_seguidas   integer     NOT NULL DEFAULT 0 CHECK (falhas_seguidas >= 0),
  bloqueado_ate     timestamptz,
  ultimo_acesso     timestamptz,
  criado_em         timestamptz NOT NULL DEFAULT now()
);
CREATE UNIQUE INDEX ux_usuario_login ON usuario (lower(login));

-- ------------------------------------------------------------------ fazenda (.NET)
CREATE TABLE fazenda (
  id          uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
  nome        text        NOT NULL CHECK (length(btrim(nome)) >= 2),
  municipio   text        NOT NULL CHECK (length(btrim(municipio)) >= 2),
  uf          char(2)     NOT NULL CHECK (uf ~ '^[A-Z]{2}$'),
  geom        geometry(MultiPolygon, 4674),
  area_ha     numeric(12, 2),
  tarefas     numeric(12, 1),
  usuario_id  uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em   timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX ix_fazenda_usuario ON fazenda (usuario_id);
CREATE INDEX ix_fazenda_geom ON fazenda USING gist (geom);

-- ------------------------------------------------------------------ area (.NET)
CREATE TABLE area (
  id          uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
  fazenda_id  uuid        NOT NULL REFERENCES fazenda (id) ON DELETE RESTRICT,
  nome        text        NOT NULL CHECK (length(btrim(nome)) >= 2),
  tipo        text        NOT NULL CHECK (tipo IN ('pasto', 'caatinga', 'piquete', 'represa')),
  geom        geometry(MultiPolygon, 4674) NOT NULL CHECK (ST_IsValid(geom)),
  tarefas     numeric(12, 1) NOT NULL DEFAULT 0,
  ativa       boolean     NOT NULL DEFAULT true,
  criado_em   timestamptz NOT NULL DEFAULT now(),
  -- O job compara com a data da última leitura: desenho novo reprocessa o histórico inteiro
  desenho_alterado_em timestamptz NOT NULL DEFAULT now()
);
CREATE UNIQUE INDEX ux_area_nome ON area (fazenda_id, lower(nome));
CREATE INDEX ix_area_geom ON area USING gist (geom);

-- Hectares e tarefas sempre recalculados a partir do desenho
CREATE FUNCTION fazenda_calcular_area() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NEW.geom IS NULL THEN
    NEW.area_ha := NULL;
    NEW.tarefas := NULL;
  ELSE
    NEW.area_ha := round((ST_Area(NEW.geom::geography) / 10000.0)::numeric, 2);
    NEW.tarefas := area_em_tarefas(NEW.geom);
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_fazenda_area BEFORE INSERT OR UPDATE OF geom ON fazenda
  FOR EACH ROW EXECUTE FUNCTION fazenda_calcular_area();

CREATE FUNCTION area_calcular_tarefas() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  NEW.tarefas := area_em_tarefas(NEW.geom);
  IF TG_OP = 'UPDATE' AND NOT ST_Equals(NEW.geom, OLD.geom) THEN
    NEW.desenho_alterado_em := now();
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_area_tarefas BEFORE INSERT OR UPDATE OF geom ON area
  FOR EACH ROW EXECUTE FUNCTION area_calcular_tarefas();

-- ------------------------------------------------------------------ imagem (Python)
CREATE TABLE imagem (
  id          bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  data        date        NOT NULL,
  satelite    text        NOT NULL,
  -- Id da cena no catálogo STAC (Earth Search): o job faz upsert por ele
  cena_id     text        NOT NULL UNIQUE,
  nuvem_cena  double precision CHECK (nuvem_cena BETWEEN 0 AND 100),
  criado_em   timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX ix_imagem_data ON imagem (data);

-- ------------------------------------------------------------------ leitura (Python)
CREATE TABLE leitura (
  id           bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  area_id      uuid        NOT NULL REFERENCES area (id) ON DELETE CASCADE,
  imagem_id    bigint      NOT NULL REFERENCES imagem (id) ON DELETE CASCADE,
  -- Trava de sanidade também no banco: índice fora de [-1, 1] é erro de conversão
  ndvi         double precision NOT NULL CHECK (ndvi BETWEEN -1 AND 1),
  ndti         double precision NOT NULL CHECK (ndti BETWEEN -1 AND 1),
  ndvi_p25     double precision CHECK (ndvi_p25 BETWEEN -1 AND 1),
  ndvi_p75     double precision CHECK (ndvi_p75 BETWEEN -1 AND 1),
  pct_limpa    double precision NOT NULL CHECK (pct_limpa BETWEEN 0 AND 100),
  -- Só entra no que o produtor vê com 80% ou mais da área sem nuvem; as outras ficam para auditoria
  valida       boolean     NOT NULL,
  criado_em    timestamptz NOT NULL DEFAULT now(),
  CONSTRAINT ux_leitura UNIQUE (area_id, imagem_id),
  CONSTRAINT ck_leitura_valida CHECK (NOT valida OR pct_limpa >= 80)
);

-- ------------------------------------------------------------------ faixa_normal (Python)
-- Por área, índice e mês: estatística das medianas mensais dos anos ANTERIORES ao atual.
CREATE TABLE faixa_normal (
  area_id         uuid    NOT NULL REFERENCES area (id) ON DELETE CASCADE,
  indice          text    NOT NULL CHECK (indice IN ('ndvi', 'ndti')),
  mes             smallint NOT NULL CHECK (mes BETWEEN 1 AND 12),
  p25             double precision NOT NULL,
  mediana         double precision NOT NULL,
  p75             double precision NOT NULL,
  menor           double precision NOT NULL,
  maior           double precision NOT NULL,
  -- Mediana daquele mês em cada ano usado: {"2019": 0.41, "2020": 0.38, ...}
  valores_anuais  jsonb   NOT NULL CHECK (jsonb_typeof(valores_anuais) = 'object'),
  anos_usados     smallint NOT NULL CHECK (anos_usados >= 0),
  ultimo_ano      smallint,
  atualizado_em   timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (area_id, indice, mes),
  CHECK (menor <= p25 AND p25 <= mediana AND mediana <= p75 AND p75 <= maior)
);

-- Desenho da área trocado: leituras e faixa antigas não valem mais; o job reprocessa o histórico
CREATE FUNCTION area_apagar_leituras() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  DELETE FROM leitura WHERE area_id = NEW.id;
  DELETE FROM faixa_normal WHERE area_id = NEW.id;
  RETURN NULL;
END $$;
CREATE TRIGGER tg_area_desenho AFTER UPDATE OF geom ON area
  FOR EACH ROW WHEN (NOT ST_Equals(OLD.geom, NEW.geom))
  EXECUTE FUNCTION area_apagar_leituras();

-- ------------------------------------------------------------------ processamento (os dois)
CREATE TABLE processamento (
  id             bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  -- agendado: cron diário; manual: botão "Processar agora" na área técnica
  origem         text        NOT NULL CHECK (origem IN ('agendado', 'manual')),
  status         text        NOT NULL DEFAULT 'pendente'
                             CHECK (status IN ('pendente', 'executando', 'concluido', 'erro')),
  pedido_por     uuid        REFERENCES usuario (id) ON DELETE SET NULL,
  pedido_em      timestamptz NOT NULL DEFAULT now(),
  inicio         timestamptz,
  fim            timestamptz,
  imagens_novas  integer     NOT NULL DEFAULT 0 CHECK (imagens_novas >= 0),
  erros          integer     NOT NULL DEFAULT 0 CHECK (erros >= 0),
  mensagem       text,
  CHECK (fim IS NULL OR inicio IS NULL OR fim >= inicio)
);
-- Um pedido na fila por vez: dois cliques em "Processar agora" não duplicam a execução
CREATE UNIQUE INDEX ux_processamento_pendente ON processamento ((true)) WHERE status = 'pendente';
CREATE INDEX ix_processamento_pedido ON processamento (pedido_em DESC);

-- ------------------------------------------------------------------ retorno_campo (.NET)
CREATE TABLE retorno_campo (
  id          bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  area_id     uuid        NOT NULL REFERENCES area (id) ON DELETE CASCADE,
  usuario_id  uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  data        date        NOT NULL,
  resposta    text        NOT NULL CHECK (resposta IN ('bate', 'nao_bate', 'nao_sei')),
  comentario  text        CHECK (comentario IS NULL OR length(comentario) <= 2000),
  -- Caminho da foto no disco do servidor (S3 a partir da fase de API)
  foto        text,
  criado_em   timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX ix_retorno_area ON retorno_campo (area_id, data DESC);

-- ------------------------------------------------------------------ infraestrutura do .NET
-- Chaves do ASP.NET Data Protection (cookies e formulários): sobrevivem a novas publicações
CREATE TABLE chave_protecao (
  id         integer     GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  nome       text        NOT NULL UNIQUE,
  xml        text        NOT NULL,
  criada_em  timestamptz NOT NULL DEFAULT now()
);
