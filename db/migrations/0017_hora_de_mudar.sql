-- "Quando mudar o lote": o app compara a comida no pasto (verde + capim seco em pé) com a do dia em que o gado
-- costuma sair dali. Os dias de saída vêm do histórico de lote_local (saída real) e do que o produtor conta
-- (saida_informada, data aproximada). Cada estimativa mostrada fica guardada, e a saída real do lote é gravada
-- nela pelo banco, para medir o acerto.

-- ------------------------------------------------------------------ saida_informada
-- "Nas últimas 3 vezes, quando você tirou o gado deste pasto?": mês e se foi no começo, meio ou fim
CREATE TABLE saida_informada (
  id          bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  area_id     uuid        NOT NULL REFERENCES area (id) ON DELETE CASCADE,
  mes         date        NOT NULL CHECK (extract(day FROM mes) = 1),
  parte       text        NOT NULL CHECK (parte IN ('comeco', 'meio', 'fim')),
  usuario_id  uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em   timestamptz NOT NULL DEFAULT now(),
  UNIQUE (area_id, mes, parte)
);
CREATE INDEX ix_saida_informada_area ON saida_informada (area_id, mes DESC);

-- ------------------------------------------------------------------ estimativa_mudanca
-- Uma por dia, por área e lote: a faixa de datas que a tela mostrou e quantas saídas ela usou
CREATE TABLE estimativa_mudanca (
  id             bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  area_id        uuid        NOT NULL REFERENCES area (id) ON DELETE CASCADE,
  lote_id        uuid        NOT NULL REFERENCES lote (id) ON DELETE CASCADE,
  data           date        NOT NULL,
  de             date        NOT NULL,
  ate            date        NOT NULL,
  saidas_usadas  integer     NOT NULL CHECK (saidas_usadas >= 2),
  aproximada     boolean     NOT NULL,
  -- Quando o lote saiu de verdade desta área (gravado pelo gatilho de lote_local)
  saida_real     date,
  criado_em      timestamptz NOT NULL DEFAULT now(),
  CHECK (de >= data AND ate >= de),
  CHECK (saida_real IS NULL OR saida_real >= data),
  UNIQUE (area_id, lote_id, data)
);
CREATE INDEX ix_estimativa_aberta ON estimativa_mudanca (lote_id, area_id) WHERE saida_real IS NULL;

-- O lote saiu da área (lote_local fechado): grava a data real nas estimativas abertas desse lote nessa área
CREATE FUNCTION estimativa_saida_real() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF OLD.ate IS NULL AND NEW.ate IS NOT NULL AND NEW.area_id IS NOT NULL THEN
    UPDATE estimativa_mudanca SET saida_real = NEW.ate
    WHERE lote_id = NEW.lote_id AND area_id = NEW.area_id AND saida_real IS NULL AND data <= NEW.ate;
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_estimativa_saida_real AFTER UPDATE OF ate ON lote_local
  FOR EACH ROW EXECUTE FUNCTION estimativa_saida_real();
