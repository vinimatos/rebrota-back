-- Ficha da fonte de água e medida do sal com o medidor de bolso (tela Qualidade da água).
--
-- A ficha é o que o produtor vê na fonte (represa, cisterna, caixa d'água, poço ou água encanada): se o gado entra na
-- água, a cor, bicho morto, o bebedouro, o piso em volta e a sombra. Vale uma por dia (o "PUT" de hoje troca a de hoje);
-- as dos outros dias ficam de histórico. As respostas viram os avisos da tela, com o que fazer e o porquê (Embrapa,
-- "Água na pecuária", cap. 5).
--
-- A medida do sal é a leitura de um medidor de bolso (condutividade em µS/cm ou mS/cm, ou sólidos dissolvidos em ppm),
-- como a pessoa leu no aparelho. A faixa sai da tabela da Embrapa Semiárido (Runyan e Bader para a condutividade,
-- Bagley e outros para os sólidos) e é conta do Core, não do banco: a tabela pode mudar sem migrar os dados. Exclui-se
-- de forma lógica (cancelado_em), como a análise de laboratório.
--
-- Para desfazer: DROP TABLE ficha_fonte_agua, medida_sal_agua; DROP FUNCTION fonte_agua_conferir;

CREATE TABLE ficha_fonte_agua (
  id             bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id     uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  -- De uma represa (área) ou de uma fonte da manutenção (cisterna, poço...), uma das duas
  area_id        uuid        REFERENCES area (id) ON DELETE CASCADE,
  estrutura_id   bigint      REFERENCES estrutura (id) ON DELETE CASCADE,
  data           date        NOT NULL,
  -- Nulo: não respondeu. O gado entrar na água só se pergunta da represa
  gado_entra     boolean,
  cor            text        CHECK (cor IN ('limpa', 'barrenta', 'verde')),
  bicho_morto    boolean,
  bebedouro      text        CHECK (bebedouro IN ('limpo', 'sujo', 'nao_tem')),
  piso           boolean,
  sombra         boolean,
  usuario_id     uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em      timestamptz NOT NULL DEFAULT now(),
  atualizado_em  timestamptz NOT NULL DEFAULT now(),
  CHECK ((area_id IS NULL) <> (estrutura_id IS NULL)),
  CHECK (gado_entra IS NULL OR area_id IS NOT NULL),
  -- Sem bebedouro não há piso em volta dele para responder
  CHECK (piso IS NULL OR bebedouro IS DISTINCT FROM 'nao_tem')
);
CREATE UNIQUE INDEX ux_ficha_fonte_agua_area ON ficha_fonte_agua (area_id, data) WHERE area_id IS NOT NULL;
CREATE UNIQUE INDEX ux_ficha_fonte_agua_estrutura ON ficha_fonte_agua (estrutura_id, data) WHERE estrutura_id IS NOT NULL;
CREATE INDEX ix_ficha_fonte_agua_fazenda ON ficha_fonte_agua (fazenda_id, data DESC);

CREATE TABLE medida_sal_agua (
  id             bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id     uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  area_id        uuid        REFERENCES area (id) ON DELETE RESTRICT,
  estrutura_id   bigint      REFERENCES estrutura (id) ON DELETE RESTRICT,
  data           date        NOT NULL,
  -- Como apareceu no aparelho, na unidade escolhida (ms_cm é o mesmo que dS/m; ppm é o mesmo que mg/L)
  valor          numeric(10, 2) NOT NULL CHECK (valor >= 0),
  unidade        text        NOT NULL CHECK (unidade IN ('us_cm', 'ms_cm', 'ppm')),
  usuario_id     uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em      timestamptz NOT NULL DEFAULT now(),
  envio          uuid,
  cancelado_em   timestamptz,
  cancelado_por  uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  CHECK ((area_id IS NULL) <> (estrutura_id IS NULL)),
  CHECK ((cancelado_em IS NULL) = (cancelado_por IS NULL)),
  -- Até o dobro da água do mar (cerca de 55 mS/cm e 35.000 ppm): acima disso é engano na leitura ou na unidade
  CHECK (unidade <> 'us_cm' OR valor <= 120000),
  CHECK (unidade <> 'ms_cm' OR valor <= 120),
  CHECK (unidade <> 'ppm' OR valor <= 80000)
);
CREATE INDEX ix_medida_sal_agua_fazenda ON medida_sal_agua (fazenda_id, data DESC) WHERE cancelado_em IS NULL;
CREATE UNIQUE INDEX ux_medida_sal_agua_envio ON medida_sal_agua (fazenda_id, envio) WHERE envio IS NOT NULL;
CREATE TRIGGER tg_medida_sal_agua_sem_apagar BEFORE DELETE ON medida_sal_agua FOR EACH ROW EXECUTE FUNCTION entrega6_sem_apagar();

-- A fonte é desta fazenda: represa ativa ou cisterna, caixa d'água, poço ou água encanada não excluída
CREATE FUNCTION fonte_agua_conferir() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NEW.area_id IS NOT NULL AND NOT EXISTS (
       SELECT 1 FROM area WHERE id = NEW.area_id AND fazenda_id = NEW.fazenda_id AND tipo = 'represa' AND ativa) THEN
    RAISE EXCEPTION 'A represa % não é desta fazenda', NEW.area_id USING ERRCODE = 'check_violation';
  END IF;
  IF NEW.estrutura_id IS NOT NULL AND NOT EXISTS (
       SELECT 1 FROM estrutura WHERE id = NEW.estrutura_id AND fazenda_id = NEW.fazenda_id
         AND tipo IN ('cisterna', 'caixa_dagua', 'poco', 'agua_encanada') AND cancelado_em IS NULL) THEN
    RAISE EXCEPTION 'A fonte % não é desta fazenda ou não é fonte de água', NEW.estrutura_id USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_ficha_fonte_agua_conferir BEFORE INSERT OR UPDATE OF area_id, estrutura_id, fazenda_id ON ficha_fonte_agua
  FOR EACH ROW EXECUTE FUNCTION fonte_agua_conferir();
CREATE TRIGGER tg_medida_sal_agua_conferir BEFORE INSERT OR UPDATE OF area_id, estrutura_id, fazenda_id ON medida_sal_agua
  FOR EACH ROW EXECUTE FUNCTION fonte_agua_conferir();
