-- Consulta por CAR, fase 2: enviar o relatório ao produtor.
--
-- O técnico de campo ou o agente de crédito manda a consulta que fez ao produtor: pelo celular dele (o login) ou por
-- uma fazenda em que o profissional está na equipe (então o destinatário é o dono dela e a fazenda já vai escolhida).
-- O produtor vê o pedido no sino de avisos e aceita (escolhendo a fazenda, quando veio pelo celular) ou recusa. Aceito,
-- o relatório aparece na fazenda. Nada se apaga: aceitar, recusar e retirar (quem enviou ou o dono, a qualquer hora)
-- só gravam a data, uma vez. A consulta continua sendo a foto do que as fontes diziam; o envio não a altera.
--
-- Regras no banco (gatilhos): só quem fez a consulta a envia; o destinatário é um produtor ativo e o dono da fazenda;
-- pela fazenda, o profissional precisa estar na equipe dela; um envio vivo (aguardando ou aceito) por consulta e
-- destinatário; o campo envio do formulário não grava duas vezes.
--
-- Para desfazer: DROP TABLE consulta_car_envio; DROP FUNCTION consulta_car_envio_inserir, consulta_car_envio_mudar.

CREATE TABLE consulta_car_envio (
  id              bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  consulta_id     uuid        NOT NULL REFERENCES consulta_car (id) ON DELETE RESTRICT,
  enviado_por     uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  -- Gerado na tela: o reenvio do mesmo formulário não grava outro envio
  envio           uuid        NOT NULL,
  destinatario_id uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  -- Escolhida por quem enviou (pela fazenda) ou pelo produtor ao aceitar (pelo celular)
  fazenda_id      uuid        REFERENCES fazenda (id) ON DELETE RESTRICT,
  pela_fazenda    boolean     NOT NULL DEFAULT false,
  enviado_em      timestamptz NOT NULL DEFAULT now(),
  aceito_em       timestamptz,
  recusado_em     timestamptz,
  retirado_em     timestamptz,
  retirado_por    uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  CHECK (enviado_por <> destinatario_id),
  CHECK (NOT pela_fazenda OR fazenda_id IS NOT NULL),
  CHECK (aceito_em IS NULL OR fazenda_id IS NOT NULL),
  CHECK (aceito_em IS NULL OR recusado_em IS NULL),
  CHECK (recusado_em IS NULL OR retirado_em IS NULL),
  CHECK ((retirado_em IS NULL) = (retirado_por IS NULL))
);
CREATE UNIQUE INDEX ux_consulta_car_envio_formulario ON consulta_car_envio (enviado_por, envio);
CREATE UNIQUE INDEX ux_consulta_car_envio_vivo ON consulta_car_envio (consulta_id, destinatario_id)
  WHERE recusado_em IS NULL AND retirado_em IS NULL;
CREATE INDEX ix_consulta_car_envio_destinatario ON consulta_car_envio (destinatario_id)
  WHERE aceito_em IS NULL AND recusado_em IS NULL AND retirado_em IS NULL;
CREATE INDEX ix_consulta_car_envio_fazenda ON consulta_car_envio (fazenda_id)
  WHERE aceito_em IS NOT NULL AND retirado_em IS NULL;

CREATE FUNCTION consulta_car_envio_inserir() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NEW.aceito_em IS NOT NULL OR NEW.recusado_em IS NOT NULL OR NEW.retirado_em IS NOT NULL THEN
    RAISE EXCEPTION 'O envio começa aguardando a resposta do produtor' USING ERRCODE = 'check_violation';
  END IF;
  IF NOT EXISTS (SELECT 1 FROM consulta_car c WHERE c.id = NEW.consulta_id AND c.usuario_id = NEW.enviado_por) THEN
    RAISE EXCEPTION 'Só quem fez a consulta pode enviá-la' USING ERRCODE = 'check_violation';
  END IF;
  IF NOT EXISTS (SELECT 1 FROM usuario u WHERE u.id = NEW.destinatario_id AND u.perfil = 'produtor' AND u.ativo) THEN
    RAISE EXCEPTION 'O relatório vai só para um produtor com acesso ativo' USING ERRCODE = 'check_violation';
  END IF;
  IF NEW.fazenda_id IS NOT NULL THEN
    IF NOT NEW.pela_fazenda THEN
      RAISE EXCEPTION 'Pelo celular, quem escolhe a fazenda é o produtor, ao aceitar' USING ERRCODE = 'check_violation';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM fazenda f WHERE f.id = NEW.fazenda_id AND f.usuario_id = NEW.destinatario_id) THEN
      RAISE EXCEPTION 'O destinatário precisa ser o dono da fazenda' USING ERRCODE = 'check_violation';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM fazenda_acesso a WHERE a.fazenda_id = NEW.fazenda_id AND a.usuario_id = NEW.enviado_por
                     AND a.removido_em IS NULL) THEN
      RAISE EXCEPTION 'Pela fazenda, só quem está na equipe dela' USING ERRCODE = 'check_violation';
    END IF;
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_consulta_car_envio_inserir BEFORE INSERT ON consulta_car_envio
  FOR EACH ROW EXECUTE FUNCTION consulta_car_envio_inserir();

-- Só três mudanças, cada uma uma vez: aceitar (com a fazenda do destinatário), recusar e retirar
CREATE FUNCTION consulta_car_envio_mudar() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'DELETE' THEN
    RAISE EXCEPTION 'O envio do relatório não se apaga: retire-o' USING ERRCODE = 'check_violation';
  END IF;
  IF NEW.consulta_id <> OLD.consulta_id OR NEW.enviado_por <> OLD.enviado_por OR NEW.envio <> OLD.envio
     OR NEW.destinatario_id <> OLD.destinatario_id OR NEW.pela_fazenda <> OLD.pela_fazenda OR NEW.enviado_em <> OLD.enviado_em
     OR (OLD.aceito_em IS NOT NULL AND NEW.aceito_em IS DISTINCT FROM OLD.aceito_em)
     OR (OLD.recusado_em IS NOT NULL AND NEW.recusado_em IS DISTINCT FROM OLD.recusado_em)
     OR (OLD.retirado_em IS NOT NULL AND (NEW.retirado_em IS DISTINCT FROM OLD.retirado_em
                                          OR NEW.retirado_por IS DISTINCT FROM OLD.retirado_por))
     OR (OLD.fazenda_id IS NOT NULL AND NEW.fazenda_id IS DISTINCT FROM OLD.fazenda_id) THEN
    RAISE EXCEPTION 'O envio só muda para aceito, recusado ou retirado, uma vez' USING ERRCODE = 'check_violation';
  END IF;
  IF OLD.retirado_em IS NOT NULL AND (NEW.aceito_em IS DISTINCT FROM OLD.aceito_em OR NEW.recusado_em IS DISTINCT FROM OLD.recusado_em) THEN
    RAISE EXCEPTION 'O envio já foi retirado' USING ERRCODE = 'check_violation';
  END IF;
  IF OLD.aceito_em IS NULL AND NEW.aceito_em IS NOT NULL
     AND NOT EXISTS (SELECT 1 FROM fazenda f WHERE f.id = NEW.fazenda_id AND f.usuario_id = NEW.destinatario_id) THEN
    RAISE EXCEPTION 'O relatório vai para uma fazenda do destinatário' USING ERRCODE = 'check_violation';
  END IF;
  IF OLD.fazenda_id IS NULL AND NEW.fazenda_id IS NOT NULL AND NEW.aceito_em IS NULL THEN
    RAISE EXCEPTION 'A fazenda é escolhida ao aceitar' USING ERRCODE = 'check_violation';
  END IF;
  -- Retira quem enviou, o destinatário ou o suporte (que grava pelo produtor, com a trilha)
  IF OLD.retirado_em IS NULL AND NEW.retirado_em IS NOT NULL
     AND NEW.retirado_por NOT IN (NEW.enviado_por, NEW.destinatario_id)
     AND NOT EXISTS (SELECT 1 FROM usuario u WHERE u.id = NEW.retirado_por AND u.suporte) THEN
    RAISE EXCEPTION 'Só quem enviou ou o produtor retira o relatório' USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_consulta_car_envio_mudar BEFORE UPDATE OR DELETE ON consulta_car_envio
  FOR EACH ROW EXECUTE FUNCTION consulta_car_envio_mudar();
