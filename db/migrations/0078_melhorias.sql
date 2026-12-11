-- Melhorias e obras: o produtor planeja no mapa da fazenda o que quer construir ou mudar (curral, balança, tronco,
-- embarcadouro, cerca, bebedouro, cocho, galpão, aguada) antes de começar a obra, e vê em 2D (o desenho em cima da
-- imagem de satélite) ou em 3D (as peças em pé, com altura). O orçamento, as fotos de como está hoje e os gastos da
-- obra ficam junto. Pronta, a obra vira uma estrutura da manutenção.
--
-- 1. estrutura: os tipos novos que uma obra pronta pode virar (curral, balança, tronco, embarcadouro, galpão).
-- 2. melhoria: a obra planejada (o nome, o que é, a situação: ideia, orçado, em obra, pronto; a previsão).
--    Não se apaga: sai da lista (arquivada_em) e volta.
-- 3. melhoria_peca: o desenho. Cada peça é de uma camada ("hoje": como está; "plano": a melhoria). Balança, tronco,
--    brete, embarcadouro, cocho, bebedouro e porteira são um ponto com largura, comprimento e giro; cerca é uma linha;
--    curral, galpão e área são um polígono. Os metros e a área saem do banco (geography). O desenho se troca inteiro a
--    cada gravação (desenho_em na melhoria diz qual versão está valendo).
-- 4. melhoria_orcamento: as linhas do orçamento (material, mão de obra, empreita). O total sai do banco.
-- 5. melhoria_foto: as fotos de referência (como está hoje, o modelo que viu no vizinho). Sai da lista, não se apaga.
-- 6. despesa: o gasto pode ser de uma obra (melhoria_id), da mesma fazenda; o rastro leva o nome da obra.
--
-- Para desfazer (antes de haver obras em produção):
--   DROP TRIGGER tg_despesa_melhoria ON despesa; DROP FUNCTION despesa_melhoria_da_fazenda;
--   ALTER TABLE despesa DROP COLUMN melhoria_id; voltar despesa_registrar_alteracao à de 0077;
--   DROP TABLE melhoria_foto, melhoria_orcamento, melhoria_peca, melhoria;
--   voltar estrutura_tipo_check ao de 0045 (antes, tirar as estruturas dos tipos novos).

-- 1. Tipos novos de estrutura -----------------------------------------------------------------------------------------

ALTER TABLE estrutura DROP CONSTRAINT estrutura_tipo_check;
ALTER TABLE estrutura ADD CONSTRAINT estrutura_tipo_check
  CHECK (tipo IN ('cerca', 'porteira', 'colchete', 'bebedouro', 'bomba', 'poco', 'cocho', 'cisterna', 'caixa_dagua', 'agua_encanada',
                  'curral', 'balanca', 'tronco', 'embarcadouro', 'galpao', 'outro'));

-- 2. A obra planejada -------------------------------------------------------------------------------------------------

CREATE TABLE melhoria (
  id             bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id     uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  nome           text        NOT NULL CHECK (length(btrim(nome)) BETWEEN 2 AND 60),
  tipo           text        NOT NULL CHECK (tipo IN ('curral', 'balanca', 'tronco', 'embarcadouro', 'cerca', 'bebedouro', 'cocho', 'galpao',
                                                      'aguada', 'outro')),
  situacao       text        NOT NULL DEFAULT 'ideia' CHECK (situacao IN ('ideia', 'orcado', 'em_obra', 'pronto')),
  -- O mês em que pretende fazer (sempre o dia 1)
  previsao       date        CHECK (previsao IS NULL OR extract(day FROM previsao) = 1),
  descricao      text        CHECK (descricao IS NULL OR length(descricao) <= 500),
  pronta_em      date,
  -- A estrutura da manutenção que a obra pronta virou
  estrutura_id   bigint      REFERENCES estrutura (id),
  -- A versão do desenho que está valendo (a gravação de outra pessoa no meio é recusada)
  desenho_em     timestamptz NOT NULL DEFAULT now(),
  usuario_id     uuid        NOT NULL REFERENCES usuario (id),
  criado_em      timestamptz NOT NULL DEFAULT now(),
  atualizado_em  timestamptz,
  atualizado_por uuid        REFERENCES usuario (id),
  arquivada_em   timestamptz,
  arquivada_por  uuid        REFERENCES usuario (id),
  envio          uuid,
  CONSTRAINT ck_melhoria_pronta CHECK (pronta_em IS NULL OR situacao = 'pronto')
);
CREATE INDEX ix_melhoria_fazenda ON melhoria (fazenda_id) WHERE arquivada_em IS NULL;
CREATE UNIQUE INDEX ux_melhoria_envio ON melhoria (fazenda_id, envio) WHERE envio IS NOT NULL;
CREATE TRIGGER tg_melhoria_nao_apaga BEFORE DELETE ON melhoria FOR EACH ROW EXECUTE FUNCTION lancamento_nao_apaga();

-- A estrutura ligada é da mesma fazenda
CREATE FUNCTION melhoria_conferir() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NEW.estrutura_id IS NOT NULL AND (TG_OP = 'INSERT' OR NEW.estrutura_id IS DISTINCT FROM OLD.estrutura_id)
     AND NOT EXISTS (SELECT 1 FROM estrutura e WHERE e.id = NEW.estrutura_id AND e.fazenda_id = NEW.fazenda_id) THEN
    RAISE EXCEPTION 'A estrutura da obra precisa ser da mesma fazenda' USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_melhoria_conferir BEFORE INSERT OR UPDATE OF estrutura_id ON melhoria
  FOR EACH ROW EXECUTE FUNCTION melhoria_conferir();

-- 3. O desenho --------------------------------------------------------------------------------------------------------

CREATE TABLE melhoria_peca (
  id            bigint       GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  melhoria_id   bigint       NOT NULL REFERENCES melhoria (id) ON DELETE CASCADE,
  fazenda_id    uuid         NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  camada        text         NOT NULL CHECK (camada IN ('hoje', 'plano')),
  modelo        text         NOT NULL CHECK (modelo IN ('balanca', 'tronco', 'brete', 'embarcadouro', 'cocho', 'bebedouro', 'porteira',
                                                        'cerca', 'curral', 'galpao', 'area')),
  geom          geometry(Geometry, 4674) NOT NULL,
  rotulo        text         CHECK (rotulo IS NULL OR length(btrim(rotulo)) BETWEEN 1 AND 40),
  largura_m     numeric(6, 2) CHECK (largura_m IS NULL OR largura_m BETWEEN 0.1 AND 200),
  comprimento_m numeric(6, 2) CHECK (comprimento_m IS NULL OR comprimento_m BETWEEN 0.1 AND 200),
  rotacao       numeric(5, 1) CHECK (rotacao IS NULL OR (rotacao >= 0 AND rotacao < 360)),
  altura_m      numeric(4, 2) CHECK (altura_m IS NULL OR altura_m BETWEEN 0.1 AND 20),
  ordem         int          NOT NULL DEFAULT 0,
  -- O formato vai com o modelo: peça é ponto (com as medidas), cerca é linha, curral, galpão e área são polígono
  CONSTRAINT ck_melhoria_peca_forma CHECK (
    CASE
      WHEN modelo IN ('cerca') THEN GeometryType(geom) = 'LINESTRING' AND largura_m IS NULL AND comprimento_m IS NULL AND rotacao IS NULL
      WHEN modelo IN ('curral', 'galpao', 'area') THEN GeometryType(geom) = 'POLYGON' AND largura_m IS NULL AND comprimento_m IS NULL AND rotacao IS NULL
      ELSE GeometryType(geom) = 'POINT' AND largura_m IS NOT NULL AND comprimento_m IS NOT NULL AND rotacao IS NOT NULL
    END),
  CONSTRAINT ck_melhoria_peca_valida CHECK (ST_IsValid(geom) AND NOT ST_IsEmpty(geom))
);
CREATE INDEX ix_melhoria_peca_melhoria ON melhoria_peca (melhoria_id);
CREATE INDEX ix_melhoria_peca_geom ON melhoria_peca USING gist (geom);

-- A peça é da fazenda da obra e fica na fazenda (até 200 m do contorno, como o ponto da estrutura); cerca de até 20 km
CREATE FUNCTION melhoria_peca_conferir() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM melhoria m WHERE m.id = NEW.melhoria_id AND m.fazenda_id = NEW.fazenda_id) THEN
    RAISE EXCEPTION 'A peça precisa ser da fazenda da obra' USING ERRCODE = 'check_violation';
  END IF;
  IF EXISTS (SELECT 1 FROM fazenda WHERE id = NEW.fazenda_id AND geom IS NOT NULL
               AND NOT ST_DWithin(geom::geography, NEW.geom::geography, 200)) THEN
    RAISE EXCEPTION 'A peça fica fora da fazenda' USING ERRCODE = 'check_violation';
  END IF;
  IF ST_Length(NEW.geom::geography) > 20000 OR ST_Area(NEW.geom::geography) > 5000000 THEN
    RAISE EXCEPTION 'A peça é grande demais' USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_melhoria_peca_conferir BEFORE INSERT OR UPDATE ON melhoria_peca
  FOR EACH ROW EXECUTE FUNCTION melhoria_peca_conferir();

-- 4. O orçamento ------------------------------------------------------------------------------------------------------

CREATE TABLE melhoria_orcamento (
  id             bigint        GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  melhoria_id    bigint        NOT NULL REFERENCES melhoria (id) ON DELETE CASCADE,
  fazenda_id     uuid          NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  descricao      text          NOT NULL CHECK (length(btrim(descricao)) BETWEEN 2 AND 80),
  quantidade     numeric(12, 2) NOT NULL CHECK (quantidade > 0 AND quantidade <= 1000000),
  unidade        text          CHECK (unidade IS NULL OR length(btrim(unidade)) BETWEEN 1 AND 12),
  valor_unitario numeric(14, 2) NOT NULL CHECK (valor_unitario >= 0 AND valor_unitario <= 100000000),
  total          numeric(16, 2) GENERATED ALWAYS AS (round(quantidade * valor_unitario, 2)) STORED,
  usuario_id     uuid          NOT NULL REFERENCES usuario (id),
  criado_em      timestamptz   NOT NULL DEFAULT now(),
  envio          uuid
);
CREATE INDEX ix_melhoria_orcamento_melhoria ON melhoria_orcamento (melhoria_id);
CREATE UNIQUE INDEX ux_melhoria_orcamento_envio ON melhoria_orcamento (melhoria_id, envio) WHERE envio IS NOT NULL;

CREATE FUNCTION melhoria_filha_da_fazenda() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM melhoria m WHERE m.id = NEW.melhoria_id AND m.fazenda_id = NEW.fazenda_id) THEN
    RAISE EXCEPTION 'O registro precisa ser da fazenda da obra' USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_melhoria_orcamento_conferir BEFORE INSERT OR UPDATE ON melhoria_orcamento
  FOR EACH ROW EXECUTE FUNCTION melhoria_filha_da_fazenda();

-- 5. As fotos ---------------------------------------------------------------------------------------------------------

CREATE TABLE melhoria_foto (
  id           bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  melhoria_id  bigint      NOT NULL REFERENCES melhoria (id) ON DELETE CASCADE,
  fazenda_id   uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  tipo         text        NOT NULL CHECK (tipo IN ('image/jpeg', 'image/png', 'image/webp', 'image/heic', 'image/heif')),
  conteudo     bytea       NOT NULL CHECK (octet_length(conteudo) BETWEEN 1 AND 8388608),
  legenda      text        CHECK (legenda IS NULL OR length(btrim(legenda)) BETWEEN 1 AND 80),
  usuario_id   uuid        NOT NULL REFERENCES usuario (id),
  criado_em    timestamptz NOT NULL DEFAULT now(),
  tirada_em    timestamptz,
  tirada_por   uuid        REFERENCES usuario (id),
  envio        uuid
);
CREATE INDEX ix_melhoria_foto_melhoria ON melhoria_foto (melhoria_id) WHERE tirada_em IS NULL;
CREATE UNIQUE INDEX ux_melhoria_foto_envio ON melhoria_foto (melhoria_id, envio) WHERE envio IS NOT NULL;
CREATE TRIGGER tg_melhoria_foto_conferir BEFORE INSERT OR UPDATE ON melhoria_foto
  FOR EACH ROW EXECUTE FUNCTION melhoria_filha_da_fazenda();
CREATE TRIGGER tg_melhoria_foto_nao_apaga BEFORE DELETE ON melhoria_foto FOR EACH ROW EXECUTE FUNCTION lancamento_nao_apaga();

-- 6. O gasto da obra --------------------------------------------------------------------------------------------------

ALTER TABLE despesa ADD COLUMN melhoria_id bigint REFERENCES melhoria (id);
CREATE INDEX ix_despesa_melhoria ON despesa (melhoria_id) WHERE melhoria_id IS NOT NULL;

-- Ao ligar, a obra é da mesma fazenda (a correção de um gasto antigo continua aceita com a obra arquivada)
CREATE FUNCTION despesa_melhoria_da_fazenda() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NEW.melhoria_id IS NOT NULL AND (TG_OP = 'INSERT' OR NEW.melhoria_id IS DISTINCT FROM OLD.melhoria_id)
     AND NOT EXISTS (SELECT 1 FROM melhoria m WHERE m.id = NEW.melhoria_id AND m.fazenda_id = NEW.fazenda_id) THEN
    RAISE EXCEPTION 'A obra do gasto precisa ser da mesma fazenda' USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_despesa_melhoria BEFORE INSERT OR UPDATE OF melhoria_id ON despesa
  FOR EACH ROW EXECUTE FUNCTION despesa_melhoria_da_fazenda();

-- O rastro leva o nome da obra, como o do lote, da engorda, da estrutura e do equipamento
CREATE OR REPLACE FUNCTION despesa_registrar_alteracao() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
  controle text[] := ARRAY['fazenda_id', 'usuario_id', 'criado_em', 'atualizado_em', 'atualizado_por', 'cancelado_em', 'cancelado_por', 'envio',
                           'ciclo_id', 'estrutura_id', 'equipamento_id', 'trajeto_id', 'melhoria_id'];
  antes jsonb;
  depois jsonb;
  operacao text;
BEGIN
  IF despesa_solta_do_lote(OLD, NEW) THEN RETURN NULL; END IF;
  antes := to_jsonb(OLD) - controle || jsonb_build_object('lote', (SELECT nome FROM lote WHERE id = OLD.lote_id),
                                                          'engorda', (SELECT nome FROM ciclo_confinamento WHERE id = OLD.ciclo_id),
                                                          'estrutura', (SELECT nome FROM estrutura WHERE id = OLD.estrutura_id),
                                                          'equipamento', (SELECT nome FROM equipamento WHERE id = OLD.equipamento_id),
                                                          'obra', (SELECT nome FROM melhoria WHERE id = OLD.melhoria_id));
  depois := to_jsonb(NEW) - controle || jsonb_build_object('lote', (SELECT nome FROM lote WHERE id = NEW.lote_id),
                                                           'engorda', (SELECT nome FROM ciclo_confinamento WHERE id = NEW.ciclo_id),
                                                           'estrutura', (SELECT nome FROM estrutura WHERE id = NEW.estrutura_id),
                                                           'equipamento', (SELECT nome FROM equipamento WHERE id = NEW.equipamento_id),
                                                           'obra', (SELECT nome FROM melhoria WHERE id = NEW.melhoria_id));
  IF NEW.cancelado_em IS NOT NULL THEN
    operacao := 'excluiu';
    depois := NULL;
  ELSIF antes = depois THEN
    RETURN NULL;
  ELSE
    operacao := 'corrigiu';
  END IF;
  INSERT INTO alteracao (fazenda_id, registro, registro_id, operacao, antes, depois, usuario_id)
  VALUES (NEW.fazenda_id, 'despesa', NEW.id, operacao, antes, depois, NEW.atualizado_por);
  RETURN NULL;
END $$;
