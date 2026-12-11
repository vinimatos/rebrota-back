-- Manutenção da fazenda (Entrega 3): as estruturas (cerca, porteira, bebedouro, bomba, poço, cocho, cisterna, caixa
-- d'água), cada uma no mapa (um ponto, opcional) e num pasto (opcional), e o que acontece com elas: problema visto,
-- reparo feito e revisão, com foto, custo e a data da próxima revisão.
--
-- Um problema fica "em aberto" até um reparo da mesma estrutura no mesmo dia ou depois. A revisão está vencida quando a
-- data marcada passou e nada foi lançado na estrutura desde então. As regras ficam no Core (ServicoManutencao).
-- O custo entra no relatório financeiro direto daqui (não vira despesa: não é lançado duas vezes).
-- Nada se apaga: estrutura e ocorrência saem com exclusão lógica (cancelado_em).
--
-- Para desfazer: DROP TABLE ocorrencia_estrutura; DROP TABLE estrutura.

CREATE TABLE estrutura (
  id             bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id     uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  tipo           text        NOT NULL CHECK (tipo IN ('cerca', 'porteira', 'bebedouro', 'bomba', 'poco', 'cocho', 'cisterna', 'caixa_dagua', 'outro')),
  nome           text        NOT NULL CHECK (length(btrim(nome)) BETWEEN 1 AND 60),
  area_id        uuid        REFERENCES area (id) ON DELETE SET NULL,
  -- Onde fica, marcado no mapa ou pelo GPS do celular (SIRGAS 2000, como o resto do desenho)
  ponto          geometry(Point, 4674),
  usuario_id     uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em      timestamptz NOT NULL DEFAULT now(),
  envio          uuid,
  cancelado_em   timestamptz,
  cancelado_por  uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  CHECK ((cancelado_em IS NULL) = (cancelado_por IS NULL))
);
CREATE INDEX ix_estrutura_fazenda ON estrutura (fazenda_id) WHERE cancelado_em IS NULL;
CREATE UNIQUE INDEX ux_estrutura_envio ON estrutura (fazenda_id, envio) WHERE envio IS NOT NULL;

-- O pasto tem de ser da mesma fazenda; o ponto, dentro dela (com folga de 200 m: a bomba pode ficar na beira do rio)
CREATE FUNCTION estrutura_conferir() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NEW.area_id IS NOT NULL AND NOT EXISTS (SELECT 1 FROM area WHERE id = NEW.area_id AND fazenda_id = NEW.fazenda_id) THEN
    RAISE EXCEPTION 'A área % não é da fazenda %', NEW.area_id, NEW.fazenda_id;
  END IF;
  IF NEW.ponto IS NOT NULL AND EXISTS (SELECT 1 FROM fazenda WHERE id = NEW.fazenda_id AND geom IS NOT NULL
       AND NOT ST_DWithin(geom::geography, NEW.ponto::geography, 200)) THEN
    RAISE EXCEPTION 'O ponto da estrutura fica fora da fazenda';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_estrutura_conferir BEFORE INSERT OR UPDATE OF area_id, ponto ON estrutura
  FOR EACH ROW EXECUTE FUNCTION estrutura_conferir();

-- ------------------------------------------------------------------ ocorrencia_estrutura
CREATE TABLE ocorrencia_estrutura (
  id               bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id       uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  estrutura_id     bigint      NOT NULL REFERENCES estrutura (id) ON DELETE RESTRICT,
  tipo             text        NOT NULL CHECK (tipo IN ('problema', 'reparo', 'revisao')),
  data             date        NOT NULL,
  descricao        text        NOT NULL CHECK (length(btrim(descricao)) BETWEEN 1 AND 300),
  custo            numeric(12, 2) CHECK (custo IS NULL OR (custo >= 0 AND custo <= 100000000)),
  proxima_revisao  date,
  foto_tipo        text        CHECK (foto_tipo IN ('image/jpeg', 'image/png', 'image/webp', 'image/heic', 'image/heif')),
  foto             bytea       CHECK (octet_length(foto) BETWEEN 1 AND 8388608),
  usuario_id       uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em        timestamptz NOT NULL DEFAULT now(),
  envio            uuid,
  cancelado_em     timestamptz,
  cancelado_por    uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  CHECK ((foto IS NULL) = (foto_tipo IS NULL)),
  CHECK (proxima_revisao IS NULL OR proxima_revisao > data),
  CHECK ((cancelado_em IS NULL) = (cancelado_por IS NULL))
);
CREATE INDEX ix_ocorrencia_estrutura ON ocorrencia_estrutura (estrutura_id, data DESC, id DESC);
CREATE UNIQUE INDEX ux_ocorrencia_envio ON ocorrencia_estrutura (estrutura_id, envio) WHERE envio IS NOT NULL;

-- A estrutura tem de ser da mesma fazenda
CREATE FUNCTION ocorrencia_conferir_estrutura() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM estrutura WHERE id = NEW.estrutura_id AND fazenda_id = NEW.fazenda_id) THEN
    RAISE EXCEPTION 'A estrutura % não é da fazenda %', NEW.estrutura_id, NEW.fazenda_id;
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_ocorrencia_estrutura BEFORE INSERT ON ocorrencia_estrutura
  FOR EACH ROW EXECUTE FUNCTION ocorrencia_conferir_estrutura();

-- Estrutura e ocorrência não se apagam; a ocorrência não se edita (só a exclusão lógica)
CREATE FUNCTION manutencao_sem_apagar() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'DELETE' THEN
    RAISE EXCEPTION 'O registro da manutenção não pode ser apagado: use a exclusão (cancelado_em)';
  END IF;
  IF TG_TABLE_NAME = 'ocorrencia_estrutura' AND (OLD.cancelado_em IS NOT NULL OR NEW.cancelado_em IS NULL
     OR (to_jsonb(NEW) - 'cancelado_em' - 'cancelado_por') <> (to_jsonb(OLD) - 'cancelado_em' - 'cancelado_por')) THEN
    RAISE EXCEPTION 'A ocorrência da manutenção só pode ser excluída, nunca editada';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_estrutura_sem_apagar BEFORE DELETE ON estrutura
  FOR EACH ROW EXECUTE FUNCTION manutencao_sem_apagar();
CREATE TRIGGER tg_ocorrencia_sem_apagar BEFORE UPDATE OR DELETE ON ocorrencia_estrutura
  FOR EACH ROW EXECUTE FUNCTION manutencao_sem_apagar();
