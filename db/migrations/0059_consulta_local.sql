-- Consulta pela localização: o técnico de campo ou o agente de crédito, na fazenda, marca o ponto onde está (GPS do
-- celular) e o Rebrota acha o CAR que contém o ponto. Sem sinal, o celular guarda o ponto e envia quando o sinal voltar.
--
-- consulta_local: o ponto marcado, sempre gravado (comprova a visita), com a hora do GPS no celular (marcado_em) e a de
-- chegada ao servidor (recebido_em: bem depois, quando foi marcado sem sinal), e o que a busca deu:
--   esperando  ainda não buscou ou a fonte estava fora do ar (motivo); dá para buscar de novo
--   escolher   mais de um CAR no ponto ou perto dele (candidatos, com a distância); o profissional escolhe
--   nenhum     nenhum CAR no ponto nem perto dele
--   consultado virou uma consulta por CAR (consulta_id); não muda mais
-- O ponto não se altera nem se apaga; só a busca anda (situação, motivo, candidatos, consulta, tentativas).
--
-- Para desfazer: DROP TABLE consulta_local; DROP FUNCTION consulta_local_regras.

CREATE TABLE consulta_local (
  id             uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
  usuario_id     uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  -- Código do formulário (sem-sinal.js): o mesmo ponto reenviado pelo celular grava uma vez só
  envio          uuid        NOT NULL,
  marcado_em     timestamptz NOT NULL,
  recebido_em    timestamptz NOT NULL DEFAULT now(),
  -- Dentro do retângulo do Brasil (as ilhas oceânicas ficam de fora: não têm CAR de fazenda)
  geom           geometry(Point, 4674) NOT NULL CHECK (ST_X(geom) BETWEEN -74.5 AND -34.0 AND ST_Y(geom) BETWEEN -34.0 AND 5.5),
  -- Precisão do GPS informada pelo celular, em metros
  precisao_m     integer     NOT NULL CHECK (precisao_m BETWEEN 0 AND 5000),
  nota           text        CHECK (length(nota) <= 120),
  situacao       text        NOT NULL DEFAULT 'esperando' CHECK (situacao IN ('esperando', 'escolher', 'nenhum', 'consultado')),
  motivo         text        CHECK (length(motivo) <= 300),
  -- [{codigo, municipio, area_ha, status, distancia_m}], do mais perto para o mais longe (0 = o ponto está dentro)
  candidatos     jsonb,
  consulta_id    uuid        REFERENCES consulta_car (id) ON DELETE RESTRICT,
  tentativas     integer     NOT NULL DEFAULT 0 CHECK (tentativas >= 0),
  processado_em  timestamptz,
  -- Relógio do celular adiantado não vale: a hora do GPS não pode ser depois da chegada
  CHECK (marcado_em <= recebido_em + interval '10 minutes'),
  CHECK ((situacao = 'consultado') = (consulta_id IS NOT NULL)),
  CHECK (situacao <> 'escolher' OR jsonb_typeof(candidatos) = 'array')
);
CREATE UNIQUE INDEX ux_consulta_local_envio ON consulta_local (usuario_id, envio);
-- "Pontos marcados" na /consulta e o limite por hora
CREATE INDEX ix_consulta_local_usuario ON consulta_local (usuario_id, recebido_em DESC);
-- Os pontos de uma consulta, no relatório
CREATE INDEX ix_consulta_local_consulta ON consulta_local (consulta_id) WHERE consulta_id IS NOT NULL;

-- Nada se apaga; o ponto, quem marcou e quando não mudam; consultado é o fim; a consulta é de quem marcou o ponto
CREATE FUNCTION consulta_local_regras() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'DELETE' THEN
    RAISE EXCEPTION 'O ponto marcado não se apaga';
  END IF;
  IF TG_OP = 'UPDATE' THEN
    IF NEW.usuario_id <> OLD.usuario_id OR NEW.envio <> OLD.envio OR NEW.marcado_em <> OLD.marcado_em
       OR NEW.recebido_em <> OLD.recebido_em OR NOT ST_Equals(NEW.geom, OLD.geom) OR NEW.precisao_m <> OLD.precisao_m
       OR NEW.nota IS DISTINCT FROM OLD.nota THEN
      RAISE EXCEPTION 'O ponto marcado não se altera';
    END IF;
    IF OLD.situacao = 'consultado' THEN
      RAISE EXCEPTION 'O ponto já virou uma consulta';
    END IF;
  END IF;
  IF NEW.consulta_id IS NOT NULL
     AND NOT EXISTS (SELECT 1 FROM consulta_car c WHERE c.id = NEW.consulta_id AND c.usuario_id = NEW.usuario_id) THEN
    RAISE EXCEPTION 'A consulta não é de quem marcou o ponto' USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_consulta_local_regras BEFORE INSERT OR UPDATE OR DELETE ON consulta_local
  FOR EACH ROW EXECUTE FUNCTION consulta_local_regras();
