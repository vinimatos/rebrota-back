-- Notificações da fazenda (sino do topo): foto nova do satélite com o que mudou nos pastos, pasto descansado que ficou
-- mais verde, pasto que não respondeu à chuva e chuva forte. A aplicação gera de hora em hora a partir das leituras e da
-- chuva já gravadas (ServicoMudancaDoPasto); a chave é única por fazenda, então gerar de novo não duplica.
-- Quem vê: o dono e a equipe da fazenda. Cada pessoa marca as suas como lidas (notificacao_lida).
--
-- Para desfazer: DROP TABLE notificacao_lida, notificacao;

CREATE TABLE notificacao (
  id          bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id  uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  tipo        text        NOT NULL CHECK (tipo IN ('foto_nova', 'descanso_respondeu', 'nao_respondeu', 'chuva_forte')),
  chave       text        NOT NULL CHECK (length(chave) BETWEEN 1 AND 200),
  data        date        NOT NULL,
  titulo      text        NOT NULL CHECK (length(btrim(titulo)) BETWEEN 1 AND 200),
  texto       text        NOT NULL CHECK (length(btrim(texto)) BETWEEN 1 AND 2000),
  -- Caminho dentro do sistema (nunca um endereço de fora)
  link        text        CHECK (link IS NULL OR (link LIKE '/%' AND link NOT LIKE '//%')),
  criada_em   timestamptz NOT NULL DEFAULT now()
);
CREATE UNIQUE INDEX ux_notificacao_chave ON notificacao (fazenda_id, chave);
CREATE INDEX ix_notificacao_fazenda ON notificacao (fazenda_id, criada_em DESC);

CREATE TABLE notificacao_lida (
  notificacao_id bigint      NOT NULL REFERENCES notificacao (id) ON DELETE CASCADE,
  usuario_id     uuid        NOT NULL REFERENCES usuario (id) ON DELETE CASCADE,
  lida_em        timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (notificacao_id, usuario_id)
);
