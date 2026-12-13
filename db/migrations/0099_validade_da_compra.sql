-- A validade da compra de ração ("comprei 52 sacos: qual a validade?"). Com ela, o estoque diz quanto de cada compra
-- ainda deve estar no depósito, gastando primeiro o que vence primeiro, e avisa o que vai vencer antes de ser usado no
-- ritmo de hoje. Opcional: a compra sem validade continua valendo como antes. Entra no rastro das correções.
--
-- Para desfazer: ALTER TABLE racao_compra DROP COLUMN vence_em;

ALTER TABLE racao_compra
  ADD COLUMN vence_em date,
  ADD CONSTRAINT ck_racao_compra_vence_em CHECK (vence_em IS NULL OR (vence_em >= data AND vence_em <= data + 1830));
