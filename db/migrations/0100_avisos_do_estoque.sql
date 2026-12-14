-- Avisos do estoque de ração: "de acordo com o que os lotes comem, o estoque acaba em X dias" e a validade das compras.
--
-- 1. notificacao: o tipo 'estoque'. O aviso é da fazenda toda (dono e equipe veem no sino), como o da chuva: a chave
--    (por produto, etapa e última entrada; ou por compra e situação da validade) impede repetir e volta a avisar depois
--    de uma compra ou contagem nova.
-- 2. estoque_aviso_email: quem pediu para receber esses avisos também por e-mail, de qual fazenda e quando; parar grava
--    a data (nada se apaga). Um pedido valendo por pessoa e fazenda. Quem deixou de ser da fazenda para de receber
--    sozinho (a consulta confere a cada rodada).
--
-- Para desfazer: DROP TABLE estoque_aviso_email; DELETE FROM notificacao WHERE tipo = 'estoque'; e voltar o CHECK do tipo de 0083.

ALTER TABLE notificacao DROP CONSTRAINT notificacao_tipo_check;
ALTER TABLE notificacao ADD CONSTRAINT notificacao_tipo_check
  CHECK (tipo IN ('foto_nova', 'descanso_respondeu', 'nao_respondeu', 'chuva_forte', 'dois_satelites', 'mercado', 'estoque'));

CREATE TABLE estoque_aviso_email (
  id          bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id  uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  usuario_id  uuid        NOT NULL REFERENCES usuario (id) ON DELETE CASCADE,
  pedido_em   timestamptz NOT NULL DEFAULT now(),
  parado_em   timestamptz,
  CHECK (parado_em IS NULL OR parado_em >= pedido_em)
);
CREATE UNIQUE INDEX ux_estoque_aviso_email ON estoque_aviso_email (fazenda_id, usuario_id) WHERE parado_em IS NULL;

-- O pedido não se apaga nem se edita: a única mudança é parar
CREATE FUNCTION estoque_aviso_email_so_parar() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'DELETE' THEN
    IF NOT EXISTS (SELECT 1 FROM fazenda WHERE id = OLD.fazenda_id) OR NOT EXISTS (SELECT 1 FROM usuario WHERE id = OLD.usuario_id) THEN
      RETURN OLD;
    END IF;
    RAISE EXCEPTION 'O pedido de avisos por e-mail não se apaga: use parar';
  END IF;
  IF OLD.parado_em IS NOT NULL OR NEW.parado_em IS NULL
     OR (to_jsonb(NEW) - 'parado_em') <> (to_jsonb(OLD) - 'parado_em') THEN
    RAISE EXCEPTION 'O pedido de avisos por e-mail só pode ser parado';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_estoque_aviso_email BEFORE UPDATE OR DELETE ON estoque_aviso_email
  FOR EACH ROW EXECUTE FUNCTION estoque_aviso_email_so_parar();
