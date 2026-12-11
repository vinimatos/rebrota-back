-- Reprodução do gado de cria: a estação de monta da fazenda e o diagnóstico de prenhez de cada lote de vacas e novilhas.
--
-- estacao_monta: o período em que as vacas ficam com o touro (ou são inseminadas), um por vez na fazenda (as estações
--   que valem não se cruzam). Corrige-se no lugar (as datas); lançada por engano sai com cancelado_em, nunca se apaga.
--   Estação com diagnóstico lançado não sai.
-- diagnostico_prenhez: o exame do lote numa estação (quantas foram examinadas e quantas estão prenhes) e, se o
--   veterinário disser pela idade da prenhez, quantas emprenharam no começo, no meio e no fim da estação. Lançado por
--   engano sai com cancelado_em. O exame só mostra a prenhez uns 30 dias depois da cobertura: antes disso, recusa.
-- O envio (código do formulário) faz o reenvio sem sinal não gravar duas vezes.
--
-- Para desfazer: DROP TABLE diagnostico_prenhez; DROP TABLE estacao_monta; DROP FUNCTION estacao_monta_conferir,
--                diagnostico_prenhez_conferir;

CREATE TABLE estacao_monta (
  id             bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id     uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  inicio         date        NOT NULL,
  fim            date        NOT NULL,
  usuario_id     uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em      timestamptz NOT NULL DEFAULT now(),
  envio          uuid,
  cancelado_em   timestamptz,
  cancelado_por  uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  -- De 21 dias (um cio) a 7 meses
  CHECK (fim - inicio BETWEEN 21 AND 210),
  CHECK ((cancelado_em IS NULL) = (cancelado_por IS NULL))
);
CREATE INDEX ix_estacao_monta_fazenda ON estacao_monta (fazenda_id, inicio DESC) WHERE cancelado_em IS NULL;
CREATE UNIQUE INDEX ux_estacao_monta_envio ON estacao_monta (fazenda_id, envio) WHERE envio IS NOT NULL;

CREATE TABLE diagnostico_prenhez (
  id             bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id     uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  lote_id        uuid        NOT NULL REFERENCES lote (id) ON DELETE CASCADE,
  estacao_id     bigint      NOT NULL REFERENCES estacao_monta (id) ON DELETE RESTRICT,
  data           date        NOT NULL,
  examinadas     integer     NOT NULL CHECK (examinadas BETWEEN 1 AND 100000),
  prenhes        integer     NOT NULL CHECK (prenhes >= 0 AND prenhes <= examinadas),
  -- Pela idade da prenhez: as que emprenharam no primeiro, no segundo e no último terço da estação (as três ou nenhuma)
  prenhes_cedo   integer     CHECK (prenhes_cedo >= 0),
  prenhes_meio   integer     CHECK (prenhes_meio >= 0),
  prenhes_tarde  integer     CHECK (prenhes_tarde >= 0),
  usuario_id     uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em      timestamptz NOT NULL DEFAULT now(),
  envio          uuid,
  cancelado_em   timestamptz,
  cancelado_por  uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  CHECK ((prenhes_cedo IS NULL AND prenhes_meio IS NULL AND prenhes_tarde IS NULL)
      OR (prenhes_cedo IS NOT NULL AND prenhes_meio IS NOT NULL AND prenhes_tarde IS NOT NULL
          AND prenhes_cedo + prenhes_meio + prenhes_tarde = prenhes)),
  CHECK ((cancelado_em IS NULL) = (cancelado_por IS NULL))
);
CREATE INDEX ix_diagnostico_prenhez_fazenda ON diagnostico_prenhez (fazenda_id, estacao_id, lote_id, data DESC) WHERE cancelado_em IS NULL;
CREATE UNIQUE INDEX ux_diagnostico_prenhez_envio ON diagnostico_prenhez (fazenda_id, envio) WHERE envio IS NOT NULL;

-- As estações que valem não se cruzam; com diagnóstico lançado, a estação não sai nem muda para depois do exame
CREATE FUNCTION estacao_monta_conferir() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NEW.cancelado_em IS NULL AND EXISTS (
       SELECT 1 FROM estacao_monta e
       WHERE e.fazenda_id = NEW.fazenda_id AND e.id <> NEW.id AND e.cancelado_em IS NULL
         AND daterange(e.inicio, e.fim, '[]') && daterange(NEW.inicio, NEW.fim, '[]')) THEN
    RAISE EXCEPTION 'A estação de monta cruza com outra da mesma fazenda' USING ERRCODE = 'check_violation';
  END IF;
  IF TG_OP = 'UPDATE' AND EXISTS (SELECT 1 FROM diagnostico_prenhez d WHERE d.estacao_id = NEW.id AND d.cancelado_em IS NULL
       AND (NEW.cancelado_em IS NOT NULL OR d.data < NEW.inicio + 30)) THEN
    RAISE EXCEPTION 'A estação tem diagnóstico de prenhez lançado' USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_estacao_monta_conferir BEFORE INSERT OR UPDATE ON estacao_monta
  FOR EACH ROW EXECUTE FUNCTION estacao_monta_conferir();

-- O lote e a estação são da fazenda; o exame é de pelo menos 30 dias depois do começo da estação
CREATE FUNCTION diagnostico_prenhez_conferir() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM lote WHERE id = NEW.lote_id AND fazenda_id = NEW.fazenda_id) THEN
    RAISE EXCEPTION 'O lote % não é da fazenda %', NEW.lote_id, NEW.fazenda_id USING ERRCODE = 'check_violation';
  END IF;
  IF NOT EXISTS (SELECT 1 FROM estacao_monta e WHERE e.id = NEW.estacao_id AND e.fazenda_id = NEW.fazenda_id AND e.cancelado_em IS NULL
                 AND NEW.data >= e.inicio + 30) THEN
    RAISE EXCEPTION 'O diagnóstico precisa de uma estação de monta da fazenda que começou pelo menos 30 dias antes' USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_diagnostico_prenhez_conferir BEFORE INSERT OR UPDATE OF lote_id, fazenda_id, estacao_id, data ON diagnostico_prenhez
  FOR EACH ROW EXECUTE FUNCTION diagnostico_prenhez_conferir();
