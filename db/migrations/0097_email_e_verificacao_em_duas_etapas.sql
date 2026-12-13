-- E-mail da conta e verificação em duas etapas (API).
--
-- 1. usuario.email: opcional. Quem entra pelo celular pode não ter; quem tem recebe os avisos (cadastro, aprovação,
--    bloqueio por senha errada) e o código de acesso. email_confirmado_em marca o e-mail já provado por um código:
--    enquanto ele está vazio, o login aceita seguir sem o código (o e-mail pode estar errado e a pessoa ficaria presa).
--    Quem já entra com um e-mail recebe esse e-mail aqui, ainda sem confirmar.
-- 2. codigo_verificacao: o código de 6 dígitos mandado por e-mail, guardado só como HMAC-SHA256 com a chave da API.
--    Vale 5 minutos, aceita 5 tentativas e é de uso único; um código novo anula os anteriores.
-- 3. aparelho_confiavel: "lembrar este aparelho" por 10 dias. O token fica num cookie HttpOnly (web) ou no cofre do
--    app; aqui só o SHA-256. Vale só com o carimbo atual do usuário: trocar a senha ou "encerrar as sessões" derruba
--    todos os aparelhos. A assinatura é um hash do navegador (sem os números de versão): o cookie copiado para outro
--    navegador não passa.
--
-- O monólito usa o mesmo banco e não conhece nada disso: as colunas são anuláveis e as tabelas são novas. Os
-- resultados do histórico de acessos (tabela acesso) não mudam: código errado entra como senha_incorreta.
--
-- Para desfazer: DROP TABLE aparelho_confiavel; DROP TABLE codigo_verificacao;
--                ALTER TABLE usuario DROP COLUMN email_confirmado_em, DROP COLUMN email;

-- 1. E-mail da conta --------------------------------------------------------------------------------------------------

ALTER TABLE usuario
  ADD COLUMN email               text        CHECK (email = lower(btrim(email)) AND email LIKE '%_@_%' AND length(email) <= 254),
  ADD COLUMN email_confirmado_em timestamptz,
  ADD CONSTRAINT usuario_email_confirmado_check CHECK (email_confirmado_em IS NULL OR email IS NOT NULL);

UPDATE usuario SET email = lower(btrim(login)) WHERE position('@' IN login) > 0 AND length(login) <= 254;

CREATE UNIQUE INDEX ux_usuario_email ON usuario (email) WHERE email IS NOT NULL;

-- 2. Código de verificação --------------------------------------------------------------------------------------------

CREATE TABLE codigo_verificacao (
  id            uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
  usuario_id    uuid        NOT NULL REFERENCES usuario (id),
  -- Por enquanto só 'login'; o campo deixa espaço para confirmar e-mail ou recuperar a senha
  finalidade    text        NOT NULL CHECK (finalidade IN ('login')),
  -- E-mail para onde o código foi (o da conta naquele momento)
  destino       text        NOT NULL CHECK (length(destino) <= 254),
  -- HMAC-SHA256 do código com a chave da API (o código mesmo só vai no e-mail)
  codigo_hash   bytea       NOT NULL CHECK (length(codigo_hash) = 32),
  criado_em     timestamptz NOT NULL DEFAULT now(),
  expira_em     timestamptz NOT NULL,
  tentativas    integer     NOT NULL DEFAULT 0 CHECK (tentativas >= 0),
  usado_em      timestamptz,
  -- Anulado por um código mais novo ou pelo limite de tentativas
  anulado_em    timestamptz,
  ip            text        CHECK (length(ip) <= 64),
  CHECK (expira_em > criado_em)
);

CREATE INDEX ix_codigo_verificacao_usuario ON codigo_verificacao (usuario_id, finalidade, criado_em DESC);

-- 3. Aparelho confiável -----------------------------------------------------------------------------------------------

CREATE TABLE aparelho_confiavel (
  id            uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
  usuario_id    uuid        NOT NULL REFERENCES usuario (id),
  -- SHA-256 do token do aparelho
  token_hash    bytea       NOT NULL UNIQUE CHECK (length(token_hash) = 32),
  carimbo       uuid        NOT NULL,
  -- SHA-256 do navegador sem os números de versão
  assinatura    bytea       NOT NULL CHECK (length(assinatura) = 32),
  criado_em     timestamptz NOT NULL DEFAULT now(),
  expira_em     timestamptz NOT NULL,
  ultimo_uso_em timestamptz,
  revogado_em   timestamptz,
  ip            text        CHECK (length(ip) <= 64),
  aparelho      text        CHECK (length(aparelho) <= 300),
  CHECK (expira_em > criado_em),
  CHECK (revogado_em IS NULL OR revogado_em >= criado_em)
);

CREATE INDEX ix_aparelho_confiavel_usuario ON aparelho_confiavel (usuario_id) WHERE revogado_em IS NULL;
