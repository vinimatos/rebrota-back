-- Anotações da visita: o técnico de campo ou o agente de crédito anota, no relatório da própria consulta por CAR, o que
-- viu no imóvel (texto e uma foto, as duas opcionais, mas não as duas vazias). Com ou sem sinal: o formulário leva o
-- código do envio e o reenvio do celular grava uma vez só.
--
-- Como a consulta, a anotação é registro da visita: só quem fez a consulta anota, e nada se altera nem se apaga (quem
-- errou anota de novo). Fica fora do relatório impresso e do enviado ao produtor: é do profissional.
--
-- Para desfazer: DROP TABLE consulta_car_nota; DROP FUNCTION consulta_car_nota_regras.

CREATE TABLE consulta_car_nota (
  id           bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  consulta_id  uuid        NOT NULL REFERENCES consulta_car (id) ON DELETE RESTRICT,
  usuario_id   uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  -- Código do formulário (sem-sinal.js)
  envio        uuid        NOT NULL,
  texto        text        CHECK (length(texto) BETWEEN 1 AND 2000),
  foto_tipo    text        CHECK (foto_tipo IN ('image/jpeg', 'image/png', 'image/webp', 'image/heic', 'image/heif')),
  foto         bytea       CHECK (octet_length(foto) BETWEEN 1 AND 8388608),
  criado_em    timestamptz NOT NULL DEFAULT now(),
  CHECK ((foto IS NULL) = (foto_tipo IS NULL)),
  CHECK (texto IS NOT NULL OR foto IS NOT NULL)
);
CREATE UNIQUE INDEX ux_consulta_car_nota_envio ON consulta_car_nota (usuario_id, envio);
-- As anotações de um relatório e o filtro "com anotação" de Minhas consultas
CREATE INDEX ix_consulta_car_nota_consulta ON consulta_car_nota (consulta_id, criado_em);

CREATE FUNCTION consulta_car_nota_regras() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'DELETE' THEN
    RAISE EXCEPTION 'A anotação da visita não se apaga';
  END IF;
  IF TG_OP = 'UPDATE' THEN
    RAISE EXCEPTION 'A anotação da visita não se altera';
  END IF;
  IF NOT EXISTS (SELECT 1 FROM consulta_car c WHERE c.id = NEW.consulta_id AND c.usuario_id = NEW.usuario_id) THEN
    RAISE EXCEPTION 'Só quem fez a consulta anota a visita' USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_consulta_car_nota_regras BEFORE INSERT OR UPDATE OR DELETE ON consulta_car_nota
  FOR EACH ROW EXECUTE FUNCTION consulta_car_nota_regras();
