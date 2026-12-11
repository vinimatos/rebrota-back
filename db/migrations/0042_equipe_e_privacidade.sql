-- Equipe da fazenda e privacidade (item 12).
--
-- 1. fazenda_acesso: além do dono (fazenda.usuario_id), quem mais usa a fazenda e com que papel.
--    gerente: vê e grava tudo o que o dono vê, menos a equipe. vaqueiro: vê a fazenda e faz os lançamentos de campo, sem as
--    telas de dinheiro. Quem lança fica como autor de cada registro (usuario_id), como já era. Sai da equipe com removido_em
--    (nunca se apaga); um usuário tem no máximo um papel ativo por fazenda.
-- 2. aceite_termo: quem aceitou qual versão do termo de uso e privacidade, e quando. A aplicação só pede o aceite quando
--    Sistema:Termo:Versao está configurado (o texto é decisão jurídica, fora do código).
-- 3. Histórico de acessos (acesso: IP e navegador): guardado por 6 meses (Marco Civil, art. 15) e apagado depois, só pela
--    função limpar_acessos_antigos (a trava continua recusando apagar ou alterar qualquer outra linha).
--
-- Para desfazer: DROP TABLE fazenda_acesso, aceite_termo; DROP FUNCTION limpar_acessos_antigos; voltar o gatilho
--                tg_acesso_imutavel para trilha_imutavel().

CREATE TABLE fazenda_acesso (
  id           bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id   uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  usuario_id   uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  papel        text        NOT NULL CHECK (papel IN ('gerente', 'vaqueiro')),
  criado_por   uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em    timestamptz NOT NULL DEFAULT now(),
  removido_em  timestamptz,
  removido_por uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  CHECK ((removido_em IS NULL) = (removido_por IS NULL))
);
CREATE UNIQUE INDEX ux_fazenda_acesso ON fazenda_acesso (fazenda_id, usuario_id) WHERE removido_em IS NULL;
CREATE INDEX ix_fazenda_acesso_usuario ON fazenda_acesso (usuario_id) WHERE removido_em IS NULL;

-- O dono não entra na própria equipe; administrador e suporte já veem tudo e não entram
CREATE FUNCTION fazenda_acesso_conferir() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF EXISTS (SELECT 1 FROM fazenda WHERE id = NEW.fazenda_id AND usuario_id = NEW.usuario_id) THEN
    RAISE EXCEPTION 'O dono já é da fazenda' USING ERRCODE = 'check_violation';
  END IF;
  IF EXISTS (SELECT 1 FROM usuario WHERE id = NEW.usuario_id AND (perfil = 'admin' OR suporte)) THEN
    RAISE EXCEPTION 'Administrador e suporte não entram na equipe' USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_fazenda_acesso_conferir BEFORE INSERT ON fazenda_acesso
  FOR EACH ROW EXECUTE FUNCTION fazenda_acesso_conferir();

CREATE TABLE aceite_termo (
  usuario_id  uuid        NOT NULL REFERENCES usuario (id) ON DELETE CASCADE,
  versao      text        NOT NULL CHECK (length(versao) BETWEEN 1 AND 40),
  aceito_em   timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (usuario_id, versao)
);

-- O histórico de acessos continua sem edição; apagar, só as linhas com mais de 6 meses e só pela função abaixo
CREATE FUNCTION acesso_imutavel() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'DELETE' AND coalesce(current_setting('rebrota.limpar_acessos', true), '') = 'sim'
     AND OLD.quando < now() - interval '6 months' THEN
    RETURN OLD;
  END IF;
  RAISE EXCEPTION 'O histórico de acessos não se altera nem se apaga';
END $$;
DROP TRIGGER tg_acesso_imutavel ON acesso;
CREATE TRIGGER tg_acesso_imutavel BEFORE UPDATE OR DELETE ON acesso
  FOR EACH ROW EXECUTE FUNCTION acesso_imutavel();

-- Apaga o histórico de acessos com mais de 6 meses e devolve quantos saíram
CREATE FUNCTION limpar_acessos_antigos() RETURNS integer LANGUAGE plpgsql AS $$
DECLARE apagados integer;
BEGIN
  PERFORM set_config('rebrota.limpar_acessos', 'sim', true);
  DELETE FROM acesso WHERE quando < now() - interval '6 months';
  GET DIAGNOSTICS apagados = ROW_COUNT;
  PERFORM set_config('rebrota.limpar_acessos', '', true);
  RETURN apagados;
END $$;
