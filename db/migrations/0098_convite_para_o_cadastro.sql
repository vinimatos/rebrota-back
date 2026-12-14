-- Código de convite para o "Criar meu acesso".
--
-- Por enquanto o Rebrota é só por convite: a conta que a pessoa cria sozinha só nasce com um código de convite válido,
-- gerado pelo suporte (o responsável pela ferramenta). O convite é a própria aprovação: a conta nasce 'aprovada', com
-- a decisão registrada em nome de quem gerou o convite.
--
-- 1. convite: o código nunca fica guardado, só o SHA-256 dele (como o token do aparelho lembrado, 0097); para
--    reconhecer o convite na lista, ficam os 4 últimos caracteres. Vale até expira_em, por usos_maximos contas (1 por
--    padrão) e, com email preenchido, só para aquele e-mail. Revogar é lógico (revogado_em): nada se apaga.
-- 2. usuario.convite_id: qual convite criou a conta (nulo nas contas de antes e nas criadas pela área técnica, pelo
--    suporte ou pelo dono da fazenda).
-- 3. Regras no banco: usos nunca passa de usos_maximos (duas contas ao mesmo tempo com o último uso: uma só entra),
--    uso só sobe, o código e quem gerou não mudam, e convite não se apaga.
--
-- Para desfazer: DROP TRIGGER tg_convite_proteger ON convite; DROP FUNCTION convite_proteger();
--                ALTER TABLE usuario DROP COLUMN convite_id; DROP TABLE convite;

CREATE TABLE convite (
  id            bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  -- SHA-256 (hex) do código normalizado (maiúsculas, sem espaço nem hífen)
  codigo_hash   text        NOT NULL CHECK (codigo_hash ~ '^[0-9a-f]{64}$'),
  final         text        NOT NULL CHECK (final ~ '^[2-9A-Z]{4}$'),
  -- Para quem o suporte gerou (anotação, só para o suporte reconhecer)
  para          text        CHECK (para IS NULL OR length(btrim(para)) BETWEEN 2 AND 120),
  -- Preenchido: só este e-mail (em minúsculas) cria a conta com o convite
  email         text        CHECK (email IS NULL OR (email = lower(btrim(email)) AND email LIKE '%_@_%')),
  usos_maximos  integer     NOT NULL DEFAULT 1 CHECK (usos_maximos BETWEEN 1 AND 100),
  usos          integer     NOT NULL DEFAULT 0 CHECK (usos >= 0),
  expira_em     timestamptz NOT NULL,
  criado_em     timestamptz NOT NULL DEFAULT now(),
  criado_por    uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  revogado_em   timestamptz,
  revogado_por  uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  CONSTRAINT ck_convite_usos CHECK (usos <= usos_maximos),
  CONSTRAINT ck_convite_validade CHECK (expira_em > criado_em),
  CONSTRAINT ck_convite_revogado CHECK ((revogado_em IS NULL) = (revogado_por IS NULL))
);
CREATE UNIQUE INDEX ux_convite_codigo ON convite (codigo_hash);
CREATE INDEX ix_convite_criado_em ON convite (criado_em DESC);

ALTER TABLE usuario ADD COLUMN convite_id bigint REFERENCES convite (id) ON DELETE RESTRICT;
CREATE INDEX ix_usuario_convite ON usuario (convite_id) WHERE convite_id IS NOT NULL;

-- O código, quem gerou e quando não mudam; o uso só sobe; a revogação não se desfaz; o convite não se apaga
CREATE FUNCTION convite_proteger() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'DELETE' THEN
    RAISE EXCEPTION 'O convite não se apaga: revogue.' USING ERRCODE = 'check_violation';
  END IF;
  IF NEW.codigo_hash <> OLD.codigo_hash OR NEW.final <> OLD.final OR NEW.criado_por <> OLD.criado_por OR NEW.criado_em <> OLD.criado_em THEN
    RAISE EXCEPTION 'O código do convite e quem o gerou não mudam.' USING ERRCODE = 'check_violation';
  END IF;
  IF NEW.usos < OLD.usos THEN
    RAISE EXCEPTION 'O uso do convite só sobe.' USING ERRCODE = 'check_violation';
  END IF;
  IF OLD.revogado_em IS NOT NULL AND (NEW.revogado_em IS DISTINCT FROM OLD.revogado_em OR NEW.revogado_por IS DISTINCT FROM OLD.revogado_por) THEN
    RAISE EXCEPTION 'O convite revogado continua revogado.' USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END;
$$;

CREATE TRIGGER tg_convite_proteger BEFORE UPDATE OR DELETE ON convite
  FOR EACH ROW EXECUTE FUNCTION convite_proteger();
