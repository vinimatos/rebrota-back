-- Painel de suporte (o responsável pela ferramenta, "super root"), histórico de acessos e
-- importação do resultado do script Python rodado localmente.

-- ------------------------------------------------------------------ suporte
-- Marcado direto no banco, nunca pelas telas:
--   UPDATE usuario SET suporte = true WHERE lower(login) = 'voce@exemplo.com';
-- Quem tem a marcação vê tudo (área técnica e painéis de todos os produtores) e o painel de suporte,
-- e some da lista de usuários da área técnica, onde ninguém consegue alterá-lo.
ALTER TABLE usuario ADD COLUMN suporte boolean NOT NULL DEFAULT false;

-- Ligar ou desligar a marcação derruba as sessões abertas: o acesso novo vale a partir da próxima entrada
CREATE FUNCTION usuario_suporte_renova_sessao() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NEW.suporte IS DISTINCT FROM OLD.suporte THEN
    NEW.carimbo := gen_random_uuid();
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_usuario_suporte BEFORE UPDATE OF suporte ON usuario
  FOR EACH ROW EXECUTE FUNCTION usuario_suporte_renova_sessao();

-- Trilhas só de inclusão: ninguém altera nem apaga o que aconteceu
CREATE FUNCTION trilha_imutavel() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  RAISE EXCEPTION 'A trilha % não pode ser alterada nem apagada.', TG_TABLE_NAME;
END $$;

-- ------------------------------------------------------------------ acesso
-- Cada entrada, saída e tentativa recusada, com o login digitado, o IP e o navegador
CREATE TABLE acesso (
  id          bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  quando      timestamptz NOT NULL DEFAULT now(),
  usuario_id  uuid        REFERENCES usuario (id) ON DELETE SET NULL,
  login       text        NOT NULL,
  resultado   text        NOT NULL CHECK (resultado IN
                ('entrou', 'saiu', 'senha_incorreta', 'login_desconhecido', 'usuario_desativado', 'bloqueou', 'tentou_bloqueado')),
  ip          text,
  navegador   text
);
CREATE INDEX ix_acesso_quando ON acesso (quando DESC);
CREATE INDEX ix_acesso_usuario ON acesso (usuario_id, quando DESC);
CREATE TRIGGER tg_acesso_imutavel BEFORE UPDATE OR DELETE ON acesso
  FOR EACH ROW EXECUTE FUNCTION trilha_imutavel();

-- ------------------------------------------------------------------ evento_suporte
CREATE TABLE evento_suporte (
  id          bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  quando      timestamptz NOT NULL DEFAULT now(),
  autor       text        NOT NULL,
  -- Acesso alvo da ação; vazio nas ações sobre o sistema
  usuario_id  uuid        REFERENCES usuario (id) ON DELETE SET NULL,
  descricao   text        NOT NULL CHECK (length(btrim(descricao)) > 0)
);
CREATE INDEX ix_evento_suporte_quando ON evento_suporte (quando DESC, id DESC);
CREATE TRIGGER tg_evento_suporte_imutavel BEFORE UPDATE OR DELETE ON evento_suporte
  FOR EACH ROW EXECUTE FUNCTION trilha_imutavel();

-- ------------------------------------------------------------------ importação
-- Enquanto o job roda na máquina do responsável, o resultado (serie_cenas.csv) é enviado pela área
-- técnica e a aplicação grava imagens, leituras e faixa normal. Fica registrado como um processamento.
ALTER TABLE processamento DROP CONSTRAINT processamento_origem_check;
ALTER TABLE processamento ADD CONSTRAINT processamento_origem_check CHECK (origem IN ('agendado', 'manual', 'importacao'));
ALTER TABLE processamento ADD COLUMN arquivo text;
ALTER TABLE processamento ADD COLUMN fazenda_id uuid REFERENCES fazenda (id) ON DELETE SET NULL;
