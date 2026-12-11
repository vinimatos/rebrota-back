-- Sessão da API (app e front): o login devolve um token de acesso curto (JWT, sem gravação) e um token de renovação
-- longo, que fica aqui só como hash (SHA-256). Cada renovação usa o token uma vez e grava um novo (rotação): se um
-- token já usado volta, alguém o copiou, e todas as sessões abertas da pessoa terminam.
--
-- O carimbo do usuário (usuario.carimbo) também vale aqui: trocar a senha, desativar o acesso ou "encerrar as
-- sessões" troca o carimbo, e a renovação gravada com o carimbo antigo é recusada.
--
-- Nada se apaga pela tela: a sessão termina com usada_em (renovou) ou encerrada_em (saiu, reuso, carimbo trocado).
-- As vencidas há mais de 6 meses saem na limpeza, como o histórico de acessos.
--
-- Para desfazer: DROP TABLE sessao_api;

CREATE TABLE sessao_api (
  id            uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
  usuario_id    uuid        NOT NULL REFERENCES usuario (id),
  -- SHA-256 do token de renovação (o token mesmo só existe no aparelho)
  token_hash    bytea       NOT NULL UNIQUE CHECK (length(token_hash) = 32),
  carimbo       uuid        NOT NULL,
  -- Todas as renovações de um mesmo login (o reuso de um token encerra a família inteira)
  familia       uuid        NOT NULL,
  criada_em     timestamptz NOT NULL DEFAULT now(),
  expira_em     timestamptz NOT NULL,
  usada_em      timestamptz,
  encerrada_em  timestamptz,
  ip            text        CHECK (length(ip) <= 64),
  aparelho      text        CHECK (length(aparelho) <= 300),
  CHECK (expira_em > criada_em),
  CHECK (usada_em IS NULL OR usada_em >= criada_em),
  CHECK (encerrada_em IS NULL OR encerrada_em >= criada_em)
);

CREATE INDEX ix_sessao_api_usuario ON sessao_api (usuario_id) WHERE usada_em IS NULL AND encerrada_em IS NULL;
CREATE INDEX ix_sessao_api_familia ON sessao_api (familia);
