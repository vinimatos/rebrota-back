-- Convites do produtor: quem usa o Rebrota chama outros fazendeiros, com o convite indo por e-mail.
--
-- Até aqui só o suporte gerava convite (0098), e o código era passado à mão. Agora o produtor dono de fazenda e o
-- administrador mandam convites pela tela "Convidar fazendeiros": o convite vai preso ao e-mail de quem recebe, vale
-- 30 dias e cria uma conta só. O suporte decide quantos cada um pode ter valendo ao mesmo tempo.
--
-- 1. convite.origem: 'suporte' (painel do suporte, código passado à mão) ou 'pessoa' (tela de convites, por e-mail).
--    convite.fazenda_id: a fazenda em nome da qual foi o convite ("a Fazenda Campo Formoso convidou você"); nula no
--    do suporte e no de quem não tem fazenda. convite.email_enviado_em: quando o e-mail saiu (nulo: não saiu, e quem
--    convidou manda pelo WhatsApp ou copia o link).
-- 2. convite_limite_padrao: quantos convites cada perfil pode ter ao mesmo tempo (valendo ou já aceitos; cancelado e
--    vencido devolvem a vaga). Limite nulo = sem limite, que é como começa. Zero = não convida.
-- 3. usuario.convites_regra / convites_limite: a exceção por pessoa. 'padrao' segue o perfil; 'sem_limite'; 'limite'
--    com o número em convites_limite.
--
-- Para desfazer: DROP TABLE convite_limite_padrao; ALTER TABLE usuario DROP CONSTRAINT ck_usuario_convites_limite,
--                DROP COLUMN convites_regra, DROP COLUMN convites_limite; DROP INDEX ix_convite_criado_por;
--                ALTER TABLE convite DROP COLUMN origem, DROP COLUMN fazenda_id, DROP COLUMN email_enviado_em;

ALTER TABLE convite
  ADD COLUMN origem           text        NOT NULL DEFAULT 'suporte' CHECK (origem IN ('suporte', 'pessoa')),
  ADD COLUMN fazenda_id       uuid        REFERENCES fazenda (id) ON DELETE SET NULL,
  ADD COLUMN email_enviado_em timestamptz;
-- O convite de pessoa sempre vai para um e-mail e cria uma conta só
ALTER TABLE convite ADD CONSTRAINT ck_convite_de_pessoa CHECK (origem = 'suporte' OR (email IS NOT NULL AND usos_maximos = 1));
CREATE INDEX ix_convite_criado_por ON convite (criado_por, criado_em DESC);

CREATE TABLE convite_limite_padrao (
  perfil         text        PRIMARY KEY CHECK (perfil IN ('produtor', 'admin')),
  limite         integer     CHECK (limite IS NULL OR limite BETWEEN 0 AND 1000),
  atualizado_em  timestamptz NOT NULL DEFAULT now(),
  atualizado_por uuid        REFERENCES usuario (id) ON DELETE RESTRICT
);
INSERT INTO convite_limite_padrao (perfil, limite) VALUES ('produtor', NULL), ('admin', NULL);

ALTER TABLE usuario
  ADD COLUMN convites_regra  text    NOT NULL DEFAULT 'padrao' CHECK (convites_regra IN ('padrao', 'sem_limite', 'limite')),
  ADD COLUMN convites_limite integer CHECK (convites_limite IS NULL OR convites_limite BETWEEN 0 AND 1000),
  ADD CONSTRAINT ck_usuario_convites_limite CHECK ((convites_regra = 'limite') = (convites_limite IS NOT NULL));
