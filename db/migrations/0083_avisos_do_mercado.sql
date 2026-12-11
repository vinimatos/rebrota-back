-- Avisos do mercado (fase 1 do "Mercado do boi", docs/mercado-do-boi.md): só para quem pede, na própria tela.
--
-- 1. mercado_aviso_pedido: quem pediu os avisos de qual fazenda e quando; parar grava a data (nada se apaga). Um pedido
--    valendo por pessoa e fazenda. Quem recebe é o dono ou o gerente: o vaqueiro não vê dinheiro, e o pedido de quem
--    deixou de ser da fazenda (ou virou vaqueiro) para de valer sozinho (a consulta confere a cada rodada).
-- 2. mercado_aviso_lote: o preço da arroba do último aviso de cada lote (ou o do dia em que o primeiro pedido da fazenda
--    passou a valer). O aviso compara a conta do lote nesse preço com a conta no preço de hoje, então só o mercado
--    dispara o aviso (mudar a compra ou o peso do lote, não). avisado_em: o último aviso, para o limite de um por semana.
-- 3. Dois parâmetros novos no catálogo (alertas): o limite de um aviso por lote a cada 7 dias e a mudança na conta do
--    lote que vale avisar (5% do custo do lote).
-- 4. notificacao.usuario_id: a notificação de uma pessoa só (o aviso do mercado vai para quem pediu, não para a equipe).
--
-- Para desfazer: DELETE FROM parametro_confinamento WHERE chave LIKE 'aviso_mercado_%'; DROP TABLE mercado_aviso_lote, mercado_aviso_pedido; DELETE FROM notificacao WHERE tipo = 'mercado';
-- ALTER TABLE notificacao DROP COLUMN usuario_id; e voltar o CHECK do tipo de 0053.

CREATE TABLE mercado_aviso_pedido (
  id          bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id  uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  usuario_id  uuid        NOT NULL REFERENCES usuario (id) ON DELETE CASCADE,
  pedido_em   timestamptz NOT NULL DEFAULT now(),
  parado_em   timestamptz,
  CHECK (parado_em IS NULL OR parado_em >= pedido_em)
);
CREATE UNIQUE INDEX ux_mercado_aviso_pedido ON mercado_aviso_pedido (fazenda_id, usuario_id) WHERE parado_em IS NULL;

-- O pedido não se apaga nem se edita: a única mudança é parar
CREATE FUNCTION mercado_aviso_pedido_so_parar() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'DELETE' THEN
    IF NOT EXISTS (SELECT 1 FROM fazenda WHERE id = OLD.fazenda_id) OR NOT EXISTS (SELECT 1 FROM usuario WHERE id = OLD.usuario_id) THEN
      RETURN OLD;
    END IF;
    RAISE EXCEPTION 'O pedido de avisos não se apaga: use parar';
  END IF;
  IF OLD.parado_em IS NOT NULL OR NEW.parado_em IS NULL
     OR (to_jsonb(NEW) - 'parado_em') <> (to_jsonb(OLD) - 'parado_em') THEN
    RAISE EXCEPTION 'O pedido de avisos só pode ser parado';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_mercado_aviso_pedido BEFORE UPDATE OR DELETE ON mercado_aviso_pedido
  FOR EACH ROW EXECUTE FUNCTION mercado_aviso_pedido_so_parar();

CREATE TABLE mercado_aviso_lote (
  lote_id     uuid          PRIMARY KEY REFERENCES lote (id) ON DELETE CASCADE,
  fazenda_id  uuid          NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  preco_base  numeric(12, 2) NOT NULL CHECK (preco_base > 0 AND preco_base <= 100000),
  base_em     date          NOT NULL,
  avisado_em  date,
  CHECK (avisado_em IS NULL OR avisado_em <= base_em)
);
CREATE INDEX ix_mercado_aviso_lote_fazenda ON mercado_aviso_lote (fazenda_id);

INSERT INTO parametro_confinamento (chave, grupo, nome, unidade, padrao, minimo, maximo, fonte, a_validar, ordem) VALUES
('aviso_mercado_dias', 'alertas', 'Aviso do mercado: no máximo um por lote a cada', 'dias', 7, 1, 60, 'Regra do app', false, 80),
('aviso_mercado_mudanca_pct', 'alertas', 'Aviso do mercado: mudança na conta do lote', '% do custo do lote', 5, 1, 50, 'Regra do app', false, 90);

ALTER TABLE notificacao ADD COLUMN usuario_id uuid REFERENCES usuario (id) ON DELETE CASCADE;
ALTER TABLE notificacao DROP CONSTRAINT notificacao_tipo_check;
ALTER TABLE notificacao ADD CONSTRAINT notificacao_tipo_check
  CHECK (tipo IN ('foto_nova', 'descanso_respondeu', 'nao_respondeu', 'chuva_forte', 'dois_satelites', 'mercado'));
-- O aviso do mercado é sempre de uma pessoa; os outros, da fazenda toda
ALTER TABLE notificacao ADD CONSTRAINT ck_notificacao_pessoal CHECK ((tipo = 'mercado') = (usuario_id IS NOT NULL));
