-- Consulta por CAR, fase 3: o agente de crédito vê os dados do Rebrota com a autorização do produtor.
--
-- Na análise do financiamento, o agente de crédito (perfil 'credito') precisa ver como a fazenda vai: chuva e seca,
-- rebanho, pasto e dinheiro. Ele não entra na fazenda como equipe; vê um retrato montado para terceiros, só para
-- leitura, por /consulta/fazenda/{autorizacao}, enquanto a autorização vale.
--
-- Dois começos:
--   pedido_por = 'profissional': o agente pede pelo celular do produtor (a fazenda fica nula até o aceite, e o
--     produtor a escolhe) ou por uma fazenda (a da equipe dele ou, na renovação, a que já o autorizou antes).
--   pedido_por = 'produtor': o dono autoriza direto pela fazenda, com o celular do agente; já nasce aceita.
-- Aceita, vale por até 90 dias do dia do aceite (no fuso da Bahia), com as partes que o produtor marcou. Aceitar outra
-- para o mesmo agente e fazenda (renovação) encerra a anterior (substituida_por). Recusar, tirar (revogar: o agente,
-- o produtor ou o suporte por ele) e substituir só gravam a data, uma vez cada. Nada se apaga.
--
-- autorizacao_dados_leitura: cada abertura do retrato, por parte. Só se grava com a autorização valendo e a parte
-- autorizada; não se altera nem se apaga. O produtor vê a lista na fazenda.
--
-- O modelo guarda só profissional_id: abrir para o técnico de campo depois é mexer no gatilho de inserção (perfil) e
-- no filtro das telas, sem mudar a tabela.
--
-- Para desfazer: DROP TABLE autorizacao_dados_leitura, autorizacao_dados; DROP FUNCTION autorizacao_dados_hoje, autorizacao_dados_partes_validas,
--                autorizacao_dados_conferir_aceite,
--                autorizacao_dados_valendo, autorizacao_dados_inserir, autorizacao_dados_mudar,
--                autorizacao_dados_substituir, autorizacao_dados_leitura_inserir, autorizacao_dados_leitura_imutavel.

-- Partes do retrato: ao menos uma, só as conhecidas, sem repetir
CREATE FUNCTION autorizacao_dados_partes_validas(partes text[]) RETURNS boolean LANGUAGE sql IMMUTABLE AS $$
  SELECT cardinality(partes) BETWEEN 1 AND 5
         AND partes <@ ARRAY['identificacao', 'chuva', 'rebanho', 'pasto', 'dinheiro']::text[]
         AND cardinality(partes) = (SELECT count(DISTINCT p) FROM unnest(partes) p)
$$;

CREATE TABLE autorizacao_dados (
  id              bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  profissional_id uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  produtor_id     uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  -- Nula até o aceite quando o pedido veio pelo celular do produtor
  fazenda_id      uuid        REFERENCES fazenda (id) ON DELETE RESTRICT,
  -- O relatório do CAR a partir do qual o agente pediu (opcional)
  consulta_id     uuid        REFERENCES consulta_car (id) ON DELETE RESTRICT,
  pedido_por      text        NOT NULL CHECK (pedido_por IN ('profissional', 'produtor')),
  -- Gerado na tela: o reenvio do mesmo formulário não grava outro pedido
  envio           uuid        NOT NULL,
  -- O que o agente vê. No pedido do agente, as partes padrão; no aceite, as que o produtor marcou
  partes          text[]      NOT NULL,
  pedido_em       timestamptz NOT NULL DEFAULT now(),
  aceito_em       timestamptz,
  recusado_em     timestamptz,
  -- Último dia (fuso da Bahia) em que o agente vê os dados
  valida_ate      date,
  revogado_em     timestamptz,
  revogado_por    uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  -- A autorização aceita depois para o mesmo agente e fazenda (renovação); a partir dela esta deixa de valer
  substituida_por bigint      REFERENCES autorizacao_dados (id) DEFERRABLE INITIALLY DEFERRED,
  CHECK (profissional_id <> produtor_id),
  CHECK ((aceito_em IS NULL) = (valida_ate IS NULL)),
  CHECK (aceito_em IS NULL OR fazenda_id IS NOT NULL),
  CHECK (aceito_em IS NULL OR recusado_em IS NULL),
  CHECK (recusado_em IS NULL OR revogado_em IS NULL),
  CHECK ((revogado_em IS NULL) = (revogado_por IS NULL)),
  CHECK (pedido_por = 'profissional' OR aceito_em IS NOT NULL),
  CHECK (substituida_por IS NULL OR (aceito_em IS NOT NULL AND substituida_por <> id)),
  CHECK (autorizacao_dados_partes_validas(partes))
);
CREATE UNIQUE INDEX ux_autorizacao_dados_formulario ON autorizacao_dados (pedido_por, envio);
-- Uma aceita viva (valendo ou vencida, ainda não substituída) por agente e fazenda
CREATE UNIQUE INDEX ux_autorizacao_dados_viva ON autorizacao_dados (profissional_id, fazenda_id)
  WHERE aceito_em IS NOT NULL AND revogado_em IS NULL AND substituida_por IS NULL;
-- Um pedido esperando a resposta por agente e produtor (o agente não enche o sino do produtor)
CREATE UNIQUE INDEX ux_autorizacao_dados_esperando ON autorizacao_dados (profissional_id, produtor_id)
  WHERE aceito_em IS NULL AND recusado_em IS NULL AND revogado_em IS NULL;
CREATE INDEX ix_autorizacao_dados_fazenda ON autorizacao_dados (fazenda_id) WHERE aceito_em IS NOT NULL;
CREATE INDEX ix_autorizacao_dados_profissional ON autorizacao_dados (profissional_id, pedido_em DESC);

-- "Hoje" no fuso da Bahia, como o Relogio.Hoje da aplicação
CREATE FUNCTION autorizacao_dados_hoje() RETURNS date LANGUAGE sql STABLE AS $$
  SELECT (now() AT TIME ZONE 'America/Bahia')::date
$$;

-- Valendo: aceita, não revogada, não substituída e até o último dia (inclusive). A mesma regra está no Core
-- (ServicoAutorizacaoDados.Valendo).
CREATE FUNCTION autorizacao_dados_valendo(a autorizacao_dados) RETURNS boolean LANGUAGE sql STABLE AS $$
  SELECT a.aceito_em IS NOT NULL AND a.recusado_em IS NULL AND a.revogado_em IS NULL AND a.substituida_por IS NULL
         AND a.valida_ate >= autorizacao_dados_hoje()
$$;

-- O prazo do aceite: do dia do aceite até 90 dias depois (fuso da Bahia)
CREATE FUNCTION autorizacao_dados_conferir_aceite(a autorizacao_dados) RETURNS void LANGUAGE plpgsql AS $$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM fazenda f WHERE f.id = a.fazenda_id AND f.usuario_id = a.produtor_id) THEN
    RAISE EXCEPTION 'Só o dono da fazenda autoriza' USING ERRCODE = 'check_violation';
  END IF;
  IF a.valida_ate < (a.aceito_em AT TIME ZONE 'America/Bahia')::date
     OR a.valida_ate > (a.aceito_em AT TIME ZONE 'America/Bahia')::date + 90 THEN
    RAISE EXCEPTION 'A autorização vale por até 90 dias do aceite' USING ERRCODE = 'check_violation';
  END IF;
END $$;

-- Aceitar outra para o mesmo agente e fazenda encerra a anterior (só por aqui: a trava abaixo confere a marca)
CREATE FUNCTION autorizacao_dados_substituir(a autorizacao_dados) RETURNS void LANGUAGE plpgsql AS $$
BEGIN
  PERFORM set_config('rebrota.autorizacao_substituir', 'sim', true);
  UPDATE autorizacao_dados SET substituida_por = a.id
  WHERE profissional_id = a.profissional_id AND fazenda_id = a.fazenda_id AND id <> a.id
    AND aceito_em IS NOT NULL AND revogado_em IS NULL AND substituida_por IS NULL;
  PERFORM set_config('rebrota.autorizacao_substituir', '', true);
END $$;

CREATE FUNCTION autorizacao_dados_inserir() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  -- O mesmo formulário de novo: o índice único recusa (ou o ON CONFLICT ignora) sem trocar a anterior por uma que não
  -- vai existir
  IF EXISTS (SELECT 1 FROM autorizacao_dados d WHERE d.pedido_por = NEW.pedido_por AND d.envio = NEW.envio) THEN
    RETURN NEW;
  END IF;
  IF NEW.recusado_em IS NOT NULL OR NEW.revogado_em IS NOT NULL OR NEW.substituida_por IS NOT NULL THEN
    RAISE EXCEPTION 'A autorização começa sem resposta' USING ERRCODE = 'check_violation';
  END IF;
  IF NOT EXISTS (SELECT 1 FROM usuario u WHERE u.id = NEW.profissional_id AND u.perfil = 'credito' AND u.ativo) THEN
    RAISE EXCEPTION 'Só o agente de crédito com acesso ativo vê os dados da fazenda' USING ERRCODE = 'check_violation';
  END IF;
  IF NOT EXISTS (SELECT 1 FROM usuario u WHERE u.id = NEW.produtor_id AND u.perfil = 'produtor' AND u.ativo) THEN
    RAISE EXCEPTION 'Quem autoriza é um produtor com acesso ativo' USING ERRCODE = 'check_violation';
  END IF;
  IF NEW.consulta_id IS NOT NULL
     AND NOT EXISTS (SELECT 1 FROM consulta_car c WHERE c.id = NEW.consulta_id AND c.usuario_id = NEW.profissional_id) THEN
    RAISE EXCEPTION 'O pedido sai de uma consulta do próprio agente' USING ERRCODE = 'check_violation';
  END IF;

  IF NEW.pedido_por = 'profissional' THEN
    IF NEW.aceito_em IS NOT NULL THEN
      RAISE EXCEPTION 'O pedido do agente começa esperando a resposta do produtor' USING ERRCODE = 'check_violation';
    END IF;
    -- Pela fazenda: o destinatário é o dono, e o agente está na equipe dela ou já foi autorizado nela (renovação)
    IF NEW.fazenda_id IS NOT NULL THEN
      IF NOT EXISTS (SELECT 1 FROM fazenda f WHERE f.id = NEW.fazenda_id AND f.usuario_id = NEW.produtor_id) THEN
        RAISE EXCEPTION 'O pedido vai para o dono da fazenda' USING ERRCODE = 'check_violation';
      END IF;
      IF NOT EXISTS (SELECT 1 FROM fazenda_acesso a WHERE a.fazenda_id = NEW.fazenda_id AND a.usuario_id = NEW.profissional_id
                       AND a.removido_em IS NULL)
         AND NOT EXISTS (SELECT 1 FROM autorizacao_dados d WHERE d.fazenda_id = NEW.fazenda_id
                           AND d.profissional_id = NEW.profissional_id AND d.aceito_em IS NOT NULL) THEN
        RAISE EXCEPTION 'Pela fazenda, só quem está na equipe dela ou já foi autorizado nela' USING ERRCODE = 'check_violation';
      END IF;
    END IF;
  ELSE
    -- O produtor autoriza direto, pela fazenda dele
    IF NEW.consulta_id IS NOT NULL THEN
      RAISE EXCEPTION 'A autorização direta não sai de uma consulta' USING ERRCODE = 'check_violation';
    END IF;
    PERFORM autorizacao_dados_conferir_aceite(NEW);
    PERFORM autorizacao_dados_substituir(NEW);
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_autorizacao_dados_inserir BEFORE INSERT ON autorizacao_dados
  FOR EACH ROW EXECUTE FUNCTION autorizacao_dados_inserir();

-- Só quatro mudanças, cada uma uma vez: aceitar (com a fazenda, as partes e o prazo), recusar, revogar e substituir
CREATE FUNCTION autorizacao_dados_mudar() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
  aceitando boolean;
BEGIN
  IF TG_OP = 'DELETE' THEN
    RAISE EXCEPTION 'A autorização não se apaga: tire-a' USING ERRCODE = 'check_violation';
  END IF;
  aceitando := OLD.aceito_em IS NULL AND NEW.aceito_em IS NOT NULL;
  IF NEW.profissional_id <> OLD.profissional_id OR NEW.produtor_id <> OLD.produtor_id OR NEW.pedido_por <> OLD.pedido_por
     OR NEW.envio <> OLD.envio OR NEW.pedido_em <> OLD.pedido_em OR NEW.consulta_id IS DISTINCT FROM OLD.consulta_id
     OR (OLD.aceito_em IS NOT NULL AND NEW.aceito_em IS DISTINCT FROM OLD.aceito_em)
     OR (OLD.recusado_em IS NOT NULL AND NEW.recusado_em IS DISTINCT FROM OLD.recusado_em)
     OR (OLD.revogado_em IS NOT NULL AND (NEW.revogado_em IS DISTINCT FROM OLD.revogado_em
                                          OR NEW.revogado_por IS DISTINCT FROM OLD.revogado_por))
     OR (OLD.substituida_por IS NOT NULL AND NEW.substituida_por IS DISTINCT FROM OLD.substituida_por)
     OR (OLD.fazenda_id IS NOT NULL AND NEW.fazenda_id IS DISTINCT FROM OLD.fazenda_id)
     OR (NOT aceitando AND (NEW.partes <> OLD.partes OR NEW.valida_ate IS DISTINCT FROM OLD.valida_ate
                            OR NEW.fazenda_id IS DISTINCT FROM OLD.fazenda_id)) THEN
    RAISE EXCEPTION 'A autorização só muda para aceita, recusada, tirada ou renovada, uma vez' USING ERRCODE = 'check_violation';
  END IF;
  -- Respondida ou tirada, não se aceita nem se recusa mais
  IF (aceitando OR (OLD.recusado_em IS NULL AND NEW.recusado_em IS NOT NULL))
     AND (OLD.aceito_em IS NOT NULL OR OLD.recusado_em IS NOT NULL OR OLD.revogado_em IS NOT NULL) THEN
    RAISE EXCEPTION 'O pedido já foi respondido ou tirado' USING ERRCODE = 'check_violation';
  END IF;
  IF OLD.substituida_por IS NULL AND NEW.substituida_por IS NOT NULL THEN
    IF coalesce(current_setting('rebrota.autorizacao_substituir', true), '') <> 'sim' OR OLD.revogado_em IS NOT NULL THEN
      RAISE EXCEPTION 'A autorização só é encerrada por outra aceita para o mesmo agente e fazenda' USING ERRCODE = 'check_violation';
    END IF;
  END IF;
  IF OLD.revogado_em IS NULL AND NEW.revogado_em IS NOT NULL THEN
    IF OLD.substituida_por IS NOT NULL THEN
      RAISE EXCEPTION 'A autorização já foi trocada por outra' USING ERRCODE = 'check_violation';
    END IF;
    -- Tira quem pediu ou recebeu (o agente desiste, o produtor tira) ou o suporte em nome do produtor, com a trilha
    IF NEW.revogado_por NOT IN (NEW.profissional_id, NEW.produtor_id)
       AND NOT EXISTS (SELECT 1 FROM usuario u WHERE u.id = NEW.revogado_por AND u.suporte) THEN
      RAISE EXCEPTION 'Só o agente, o produtor ou o suporte tiram a autorização' USING ERRCODE = 'check_violation';
    END IF;
  END IF;
  IF aceitando THEN
    PERFORM autorizacao_dados_conferir_aceite(NEW);
    PERFORM autorizacao_dados_substituir(NEW);
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_autorizacao_dados_mudar BEFORE UPDATE OR DELETE ON autorizacao_dados
  FOR EACH ROW EXECUTE FUNCTION autorizacao_dados_mudar();

CREATE TABLE autorizacao_dados_leitura (
  id             bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  autorizacao_id bigint      NOT NULL REFERENCES autorizacao_dados (id) ON DELETE RESTRICT,
  parte          text        NOT NULL CHECK (parte IN ('identificacao', 'chuva', 'rebanho', 'pasto', 'dinheiro')),
  lido_em        timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX ix_autorizacao_dados_leitura ON autorizacao_dados_leitura (autorizacao_id, lido_em DESC);

-- Só se grava a leitura da parte autorizada, com a autorização valendo, e na hora
CREATE FUNCTION autorizacao_dados_leitura_inserir() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM autorizacao_dados a WHERE a.id = NEW.autorizacao_id AND autorizacao_dados_valendo(a)
                   AND NEW.parte = ANY (a.partes)) THEN
    RAISE EXCEPTION 'Leitura só de parte autorizada, com a autorização valendo' USING ERRCODE = 'check_violation';
  END IF;
  NEW.lido_em := now();
  RETURN NEW;
END $$;
CREATE TRIGGER tg_autorizacao_dados_leitura_inserir BEFORE INSERT ON autorizacao_dados_leitura
  FOR EACH ROW EXECUTE FUNCTION autorizacao_dados_leitura_inserir();

CREATE FUNCTION autorizacao_dados_leitura_imutavel() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  RAISE EXCEPTION 'O registro do que foi aberto não se altera nem se apaga' USING ERRCODE = 'check_violation';
END $$;
CREATE TRIGGER tg_autorizacao_dados_leitura_imutavel BEFORE UPDATE OR DELETE ON autorizacao_dados_leitura
  FOR EACH ROW EXECUTE FUNCTION autorizacao_dados_leitura_imutavel();
