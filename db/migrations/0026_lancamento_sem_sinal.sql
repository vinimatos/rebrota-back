-- Lançamentos feitos sem sinal: o celular guarda o formulário e envia quando o sinal volta. Se a resposta se perde
-- no caminho, o celular envia de novo; o código do formulário (envio, gerado no celular a cada tela aberta) faz o
-- banco gravar uma vez só, como já acontece no estoque de ração, nos custos e nas despesas (0024, 0025).
--
-- Um registro por envio: pesagem, mudança de lugar do lote, altura do capim e corte de 1 m².
-- "O que ele come" grava vários itens no mesmo envio: o índice não é único e a aplicação confere com o lote travado.
-- A saída do pasto contada pelo produtor é regravada inteira a cada envio, e "Isso bate?" troca a resposta do dia:
-- as duas já aceitam o reenvio sem duplicar.
--
-- Para desfazer: DROP INDEX dos índices abaixo e ALTER TABLE ... DROP COLUMN envio nas cinco tabelas.

ALTER TABLE pesagem       ADD COLUMN envio uuid;
ALTER TABLE lote_local    ADD COLUMN envio uuid;
ALTER TABLE suplemento    ADD COLUMN envio uuid;
ALTER TABLE medida_capim  ADD COLUMN envio uuid;
ALTER TABLE corte_capim   ADD COLUMN envio uuid;

CREATE UNIQUE INDEX ux_pesagem_envio       ON pesagem (lote_id, envio)       WHERE envio IS NOT NULL;
CREATE UNIQUE INDEX ux_lote_local_envio    ON lote_local (lote_id, envio)    WHERE envio IS NOT NULL;
CREATE INDEX        ix_suplemento_envio    ON suplemento (lote_id, envio)    WHERE envio IS NOT NULL;
CREATE UNIQUE INDEX ux_medida_capim_envio  ON medida_capim (area_id, envio)  WHERE envio IS NOT NULL;
CREATE UNIQUE INDEX ux_corte_capim_envio   ON corte_capim (area_id, envio)   WHERE envio IS NOT NULL;
