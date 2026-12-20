-- Aviso com o app fechado (Web Push): cada aviso novo do sino também chega no celular de quem marcou "Receber avisos do
-- app no celular", mesmo com o Rebrota fechado. Por enquanto só na web (Chrome no Android; no iPhone, com o Rebrota
-- instalado na tela de início). O app instalado (Firebase) fica para a fase do app.
--
-- 1. aparelho_push: a inscrição do navegador (o endereço do serviço de push e as duas chaves que o navegador deu). O mesmo
--    navegador é de uma pessoa só: quem entra com outra conta nele passa a inscrição para ela. Sai quando a pessoa desmarca
--    a preferência, sai da conta, ou quando o serviço de push diz que ela não existe mais.
-- 2. notificacao.push_em: quando o aviso já foi mandado aos aparelhos. Os que já existiam contam como mandados, para não
--    chegar de uma vez o que é velho.
--
-- Para desfazer: DROP TABLE aparelho_push; ALTER TABLE notificacao DROP COLUMN push_em;

CREATE TABLE aparelho_push (
  id             bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  usuario_id     uuid        NOT NULL REFERENCES usuario (id) ON DELETE CASCADE,
  endpoint       text        NOT NULL UNIQUE CHECK (length(endpoint) BETWEEN 10 AND 2000 AND endpoint LIKE 'https://%'),
  p256dh         text        NOT NULL CHECK (length(p256dh) BETWEEN 1 AND 200),
  auth           text        NOT NULL CHECK (length(auth) BETWEEN 1 AND 100),
  registrado_em  timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX aparelho_push_usuario ON aparelho_push (usuario_id);

ALTER TABLE notificacao ADD COLUMN push_em timestamptz;
UPDATE notificacao SET push_em = criada_em;
CREATE INDEX notificacao_push_pendente ON notificacao (id) WHERE push_em IS NULL;
