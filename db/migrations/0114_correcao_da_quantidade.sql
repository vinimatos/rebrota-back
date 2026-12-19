-- Corrigir o número do lote não é o lote mudar de tamanho.
--
-- Na edição do lote, quem muda a quantidade diz por quê: entrou ou saiu gado (nasceu, comprou, vendeu, morreu), com o
-- dia em que aconteceu, ou o número estava errado. A correção fica no histórico, mas não divide o consumo do estoque
-- num "antes" e num "depois": a conta usa o número certo desde a última mudança de verdade.
--
-- Os registros de antes contam como mudança (era o que o sistema fazia).
--
-- Para desfazer: ALTER TABLE lote_alteracao DROP COLUMN correcao;

ALTER TABLE lote_alteracao ADD COLUMN correcao boolean NOT NULL DEFAULT false;
ALTER TABLE lote_alteracao ADD CONSTRAINT ck_lote_alteracao_correcao CHECK (NOT correcao OR campo = 'quantidade');
