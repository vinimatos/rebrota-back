-- Confinamento (etapa 2): o curral e o lote dentro dele.
--
-- 1. O curral fica ao lado das áreas, sem ser uma: tem 5 pixels do satélite, não entra na leitura do pasto nem nas
--    travas de sobreposição. O tamanho vem do comprimento e da largura medidos (a área sai calculada no banco); o
--    ponto no mapa é opcional. Cocho em metros (comido dos dois lados conta em dobro), sombra opcional e a fonte de
--    água do curral (uma represa da fazenda ou uma cisterna, caixa d'água, poço ou água encanada). A capacidade não fica
--    gravada: é conta (ServicoCurral) e muda com os parâmetros. O curral se corrige no lugar e sai com a exclusão
--    lógica; com gado dentro, não sai.
-- 2. O lugar do lote (lote_local) pode ser um curral: curral_id, nunca junto com area_id. O lote no curral sai sozinho
--    da lotação do pasto e da "hora de mudar"; a linha do tempo conta a ida para o curral.
--
-- Para desfazer: ALTER TABLE lote_local DROP COLUMN curral_id; voltar lote_local_conferir_area e lote_local_so_fechar
--                (0004 e 0015); DROP TABLE curral; DROP FUNCTION curral_conferir.

CREATE TABLE curral (
  id                   uuid          PRIMARY KEY DEFAULT gen_random_uuid(),
  fazenda_id           uuid          NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  nome                 text          NOT NULL CHECK (length(btrim(nome)) BETWEEN 1 AND 60),
  -- Medidas do curral (metros); a área é a conta das duas
  comprimento_m        numeric(6, 1) NOT NULL CHECK (comprimento_m BETWEEN 2 AND 1000),
  largura_m            numeric(6, 1) NOT NULL CHECK (largura_m BETWEEN 2 AND 1000),
  area_m2              numeric(12, 1) GENERATED ALWAYS AS (round(comprimento_m * largura_m, 1)) STORED,
  -- Comprimento do cocho (metros); dos dois lados, cada metro serve o dobro de cabeças
  cocho_m              numeric(6, 1) CHECK (cocho_m IS NULL OR cocho_m BETWEEN 0.5 AND 2000),
  cocho_dois_lados     boolean       NOT NULL DEFAULT false,
  -- Sombra (tela ou telhado), em metros; as duas medidas ou nenhuma
  sombra_comprimento_m numeric(6, 1) CHECK (sombra_comprimento_m IS NULL OR sombra_comprimento_m BETWEEN 0.5 AND 1000),
  sombra_largura_m     numeric(6, 1) CHECK (sombra_largura_m IS NULL OR sombra_largura_m BETWEEN 0.5 AND 1000),
  sombra_m2            numeric(12, 1) GENERATED ALWAYS AS (round(sombra_comprimento_m * sombra_largura_m, 1)) STORED,
  -- Onde o gado bebe: uma represa (área do tipo represa) ou uma estrutura de água, nunca as duas
  represa_id           uuid          REFERENCES area (id) ON DELETE SET NULL,
  estrutura_agua_id    bigint        REFERENCES estrutura (id) ON DELETE SET NULL,
  -- Onde fica (SIRGAS 2000), tocado no mapa ou pelo GPS
  ponto                geometry(Point, 4674),
  usuario_id           uuid          NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em            timestamptz   NOT NULL DEFAULT now(),
  atualizado_em        timestamptz,
  atualizado_por       uuid          REFERENCES usuario (id) ON DELETE RESTRICT,
  envio                uuid,
  cancelado_em         timestamptz,
  cancelado_por        uuid          REFERENCES usuario (id) ON DELETE RESTRICT,
  CHECK ((sombra_comprimento_m IS NULL) = (sombra_largura_m IS NULL)),
  CHECK (represa_id IS NULL OR estrutura_agua_id IS NULL),
  CHECK ((atualizado_em IS NULL) = (atualizado_por IS NULL)),
  CHECK ((cancelado_em IS NULL) = (cancelado_por IS NULL))
);
-- O nome não se repete entre os currais que valem da fazenda
CREATE UNIQUE INDEX ux_curral_nome ON curral (fazenda_id, lower(btrim(nome))) WHERE cancelado_em IS NULL;
-- O mesmo formulário (reenvio do celular) não cadastra duas vezes
CREATE UNIQUE INDEX ux_curral_envio ON curral (fazenda_id, envio) WHERE envio IS NOT NULL;
CREATE INDEX ix_curral_fazenda ON curral (fazenda_id) WHERE cancelado_em IS NULL;

-- A fonte de água é da mesma fazenda (e do tipo que dá água); o ponto fica dentro da fazenda (folga de 200 m, como as
-- estruturas); o curral com gado dentro (lote ativo) não sai; o excluído não volta nem se corrige
CREATE FUNCTION curral_conferir() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'UPDATE' AND OLD.cancelado_em IS NOT NULL THEN
    RAISE EXCEPTION 'O curral excluído não se corrige';
  END IF;
  IF TG_OP = 'UPDATE' AND NEW.fazenda_id <> OLD.fazenda_id THEN
    RAISE EXCEPTION 'O curral não muda de fazenda';
  END IF;
  -- Fonte e ponto se conferem quando chegam ou mudam: a exclusão e a correção do resto não esbarram numa estrutura
  -- excluída depois nem num contorno da fazenda redesenhado
  IF NEW.represa_id IS NOT NULL AND (TG_OP = 'INSERT' OR NEW.represa_id IS DISTINCT FROM OLD.represa_id) AND NOT EXISTS (
       SELECT 1 FROM area WHERE id = NEW.represa_id AND fazenda_id = NEW.fazenda_id AND tipo = 'represa') THEN
    RAISE EXCEPTION 'A represa % não é desta fazenda', NEW.represa_id USING ERRCODE = 'check_violation';
  END IF;
  IF NEW.estrutura_agua_id IS NOT NULL AND (TG_OP = 'INSERT' OR NEW.estrutura_agua_id IS DISTINCT FROM OLD.estrutura_agua_id) AND NOT EXISTS (
       SELECT 1 FROM estrutura WHERE id = NEW.estrutura_agua_id AND fazenda_id = NEW.fazenda_id AND cancelado_em IS NULL
         AND tipo IN ('cisterna', 'caixa_dagua', 'poco', 'agua_encanada')) THEN
    RAISE EXCEPTION 'A fonte de água % não é desta fazenda ou não é cisterna, caixa d''água, poço nem água encanada', NEW.estrutura_agua_id
      USING ERRCODE = 'check_violation';
  END IF;
  IF NEW.ponto IS NOT NULL AND (TG_OP = 'INSERT' OR NOT ST_Equals(NEW.ponto, OLD.ponto) OR OLD.ponto IS NULL)
     AND EXISTS (SELECT 1 FROM fazenda WHERE id = NEW.fazenda_id AND geom IS NOT NULL
       AND NOT ST_DWithin(geom::geography, NEW.ponto::geography, 200)) THEN
    RAISE EXCEPTION 'O ponto do curral fica fora da fazenda' USING ERRCODE = 'check_violation';
  END IF;
  IF TG_OP = 'UPDATE' AND NEW.cancelado_em IS NOT NULL AND EXISTS (
       SELECT 1 FROM lote_local ll JOIN lote l ON l.id = ll.lote_id WHERE ll.curral_id = NEW.id AND ll.ate IS NULL AND l.ativo) THEN
    RAISE EXCEPTION 'O curral tem gado dentro: tire o gado antes de excluir' USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;

-- O lugar do lote: um pasto (area_id), um curral (curral_id) ou "não sei" (os dois nulos)
ALTER TABLE lote_local ADD COLUMN curral_id uuid REFERENCES curral (id) ON DELETE RESTRICT;
ALTER TABLE lote_local ADD CONSTRAINT ck_lote_local_um_lugar CHECK (area_id IS NULL OR curral_id IS NULL);
CREATE INDEX ix_lote_local_curral ON lote_local (curral_id) WHERE ate IS NULL AND curral_id IS NOT NULL;

CREATE TRIGGER tg_curral_conferir BEFORE INSERT OR UPDATE ON curral
  FOR EACH ROW EXECUTE FUNCTION curral_conferir();

-- O pasto ou o curral é da mesma fazenda do lote; o curral excluído não recebe gado
CREATE OR REPLACE FUNCTION lote_local_conferir_area() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NEW.area_id IS NOT NULL AND NOT EXISTS (
    SELECT 1 FROM lote l JOIN area a ON a.fazenda_id = l.fazenda_id WHERE l.id = NEW.lote_id AND a.id = NEW.area_id
  ) THEN
    RAISE EXCEPTION 'A área % não é da fazenda do lote %', NEW.area_id, NEW.lote_id;
  END IF;
  IF NEW.curral_id IS NOT NULL AND NOT EXISTS (
    SELECT 1 FROM lote l JOIN curral c ON c.fazenda_id = l.fazenda_id
    WHERE l.id = NEW.lote_id AND c.id = NEW.curral_id AND c.cancelado_em IS NULL
  ) THEN
    RAISE EXCEPTION 'O curral % não é da fazenda do lote % ou foi excluído', NEW.curral_id, NEW.lote_id;
  END IF;
  RETURN NEW;
END $$;

-- Histórico não se edita nem se apaga: a única mudança aceita é fechar o registro aberto (ate); apagar só junto com o
-- lote (apagar_lote_de_vez, 0015)
CREATE OR REPLACE FUNCTION lote_local_so_fechar() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'DELETE' THEN
    IF apagando_o_lote(OLD.lote_id) THEN RETURN OLD; END IF;
    RAISE EXCEPTION 'O histórico de onde o lote esteve não pode ser apagado';
  END IF;
  IF OLD.ate IS NOT NULL OR NEW.ate IS NULL
     OR NEW.lote_id <> OLD.lote_id OR NEW.area_id IS DISTINCT FROM OLD.area_id OR NEW.curral_id IS DISTINCT FROM OLD.curral_id
     OR NEW.desde <> OLD.desde THEN
    RAISE EXCEPTION 'O histórico de onde o lote esteve só pode ser fechado, nunca editado';
  END IF;
  RETURN NEW;
END $$;
