-- O solo de cada pasto e o exame de solo (docs/estudo-solo-e-manejo.md, etapas 1 e 2).
--
-- No Nordeste o solo muda de um pasto para o outro. solo_pasto guarda o que o produtor responde sobre a terra do pasto:
-- areia, misturada ou barro; quanta pedra; se é rasa; se empoça água; se tem partes diferentes; e qual é o capim. Cada
-- resposta é uma linha nova e vale a mais recente: as anteriores ficam de histórico, com quem respondeu e quando. Nulo é
-- "não sei". Nenhuma conta do app usa estas respostas ainda.
--
-- exame_solo guarda o laudo de quem fez o exame (opcional): o dia da coleta, a foto ou o PDF e poucos números, com a
-- unidade do laudo, que muda de um laboratório para outro. Um exame pode valer para vários pastos de terra parecida
-- (exame_solo_pasto). Exclui-se de forma lógica (cancelado_em), como a análise da água.
--
-- Para desfazer: DROP TABLE exame_solo_pasto, exame_solo, solo_pasto; DROP FUNCTION solo_conferir_area;

CREATE TABLE solo_pasto (
  id             bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id     uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  area_id        uuid        NOT NULL REFERENCES area (id) ON DELETE RESTRICT,
  -- Nulo: não sabe. Com partes diferentes, a resposta é da maior parte do pasto
  terra          text        CHECK (terra IN ('areia', 'misturada', 'barro')),
  pedra          text        CHECK (pedra IN ('quase_nada', 'um_pouco', 'muita')),
  rasa           boolean,
  empoca         boolean,
  partes_diferentes boolean,
  capim          text        CHECK (capim IN ('buffel', 'corrente', 'andropogon', 'braquiaria', 'humidicola', 'panicum', 'nativo', 'outro')),
  capim_outro    text        CHECK (capim_outro IS NULL OR length(btrim(capim_outro)) BETWEEN 1 AND 40),
  usuario_id     uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em      timestamptz NOT NULL DEFAULT now(),
  envio          uuid,
  CHECK (capim_outro IS NULL OR capim = 'outro')
);
CREATE INDEX ix_solo_pasto_area ON solo_pasto (area_id, id DESC);
CREATE INDEX ix_solo_pasto_fazenda ON solo_pasto (fazenda_id);
CREATE UNIQUE INDEX ux_solo_pasto_envio ON solo_pasto (fazenda_id, envio) WHERE envio IS NOT NULL;

CREATE TABLE exame_solo (
  id             bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id     uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  -- O dia da coleta da terra
  data           date        NOT NULL,
  laboratorio    text        CHECK (laboratorio IS NULL OR length(btrim(laboratorio)) BETWEEN 1 AND 80),
  -- Os números como vieram no laudo, na unidade do laudo (sem conta do app em cima)
  areia          numeric(5, 1) CHECK (areia >= 0),
  argila         numeric(5, 1) CHECK (argila >= 0),
  textura_unidade text       CHECK (textura_unidade IN ('g_por_kg', 'por_cento')),
  ph             numeric(4, 2) CHECK (ph BETWEEN 0 AND 14),
  ph_medido_em   text        CHECK (ph_medido_em IN ('agua', 'cloreto')),
  fosforo        numeric(7, 2) CHECK (fosforo >= 0),
  potassio       numeric(7, 2) CHECK (potassio >= 0),
  -- Litro e dm³ são a mesma coisa: o laudo escreve dm³
  potassio_unidade text      CHECK (potassio_unidade IN ('mg_por_litro', 'cmolc_por_litro', 'mmolc_por_litro')),
  aluminio       numeric(7, 2) CHECK (aluminio >= 0),
  aluminio_unidade text      CHECK (aluminio_unidade IN ('cmolc_por_litro', 'mmolc_por_litro')),
  saturacao_bases numeric(4, 1) CHECK (saturacao_bases BETWEEN 0 AND 100),
  observacao     text        CHECK (observacao IS NULL OR char_length(observacao) <= 500),
  -- A foto ou o PDF do laudo
  arquivo        bytea       CHECK (arquivo IS NULL OR octet_length(arquivo) BETWEEN 1 AND 8388608),
  arquivo_tipo   text        CHECK (arquivo_tipo IN ('image/jpeg', 'image/png', 'image/webp', 'image/heic', 'image/heif', 'application/pdf')),
  usuario_id     uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em      timestamptz NOT NULL DEFAULT now(),
  envio          uuid,
  cancelado_em   timestamptz,
  cancelado_por  uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  -- Número com unidade que muda de laboratório não vale sem ela
  CHECK ((areia IS NULL AND argila IS NULL) = (textura_unidade IS NULL)),
  CHECK (coalesce(areia, 0) + coalesce(argila, 0) <= CASE textura_unidade WHEN 'por_cento' THEN 100 ELSE 1000 END),
  CHECK ((ph IS NULL) = (ph_medido_em IS NULL)),
  CHECK ((potassio IS NULL) = (potassio_unidade IS NULL)),
  CHECK ((aluminio IS NULL) = (aluminio_unidade IS NULL)),
  CHECK ((arquivo IS NULL) = (arquivo_tipo IS NULL)),
  -- Exame sem o laudo e sem número nenhum não diz nada
  CHECK (arquivo IS NOT NULL OR num_nonnulls(areia, argila, ph, fosforo, potassio, aluminio, saturacao_bases) > 0),
  CHECK ((cancelado_em IS NULL) = (cancelado_por IS NULL))
);
CREATE INDEX ix_exame_solo_fazenda ON exame_solo (fazenda_id, data DESC);
CREATE UNIQUE INDEX ux_exame_solo_envio ON exame_solo (fazenda_id, envio) WHERE envio IS NOT NULL;
ALTER TABLE exame_solo ADD CONSTRAINT uq_exame_solo_fazenda UNIQUE (id, fazenda_id);

-- Os pastos em que o exame vale
CREATE TABLE exame_solo_pasto (
  exame_id       bigint      NOT NULL,
  fazenda_id     uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  area_id        uuid        NOT NULL REFERENCES area (id) ON DELETE RESTRICT,
  PRIMARY KEY (exame_id, area_id),
  FOREIGN KEY (exame_id, fazenda_id) REFERENCES exame_solo (id, fazenda_id) ON DELETE CASCADE
);
CREATE INDEX ix_exame_solo_pasto_area ON exame_solo_pasto (area_id);

-- Só pasto, piquete ou caatinga da própria fazenda (a represa não tem solo de pasto)
CREATE FUNCTION solo_conferir_area() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM area a WHERE a.id = NEW.area_id AND a.fazenda_id = NEW.fazenda_id AND a.tipo <> 'represa') THEN
    RAISE EXCEPTION 'A área % não é um pasto, piquete ou caatinga da fazenda %', NEW.area_id, NEW.fazenda_id;
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_solo_pasto_area BEFORE INSERT OR UPDATE OF area_id, fazenda_id ON solo_pasto
  FOR EACH ROW EXECUTE FUNCTION solo_conferir_area();
CREATE TRIGGER tg_exame_solo_pasto_area BEFORE INSERT OR UPDATE OF area_id, fazenda_id ON exame_solo_pasto
  FOR EACH ROW EXECUTE FUNCTION solo_conferir_area();

-- Nada destas tabelas se apaga
CREATE TRIGGER tg_solo_pasto_sem_apagar BEFORE DELETE ON solo_pasto FOR EACH ROW EXECUTE FUNCTION entrega6_sem_apagar();
CREATE TRIGGER tg_exame_solo_sem_apagar BEFORE DELETE ON exame_solo FOR EACH ROW EXECUTE FUNCTION entrega6_sem_apagar();
CREATE TRIGGER tg_exame_solo_pasto_sem_apagar BEFORE DELETE ON exame_solo_pasto FOR EACH ROW EXECUTE FUNCTION entrega6_sem_apagar();
