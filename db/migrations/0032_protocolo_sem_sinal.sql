-- Protocolo novo cadastrado sem sinal: o celular guarda o formulário e envia quando o sinal volta. Se a resposta se
-- perder no caminho, ele envia de novo; o código do formulário (envio, gerado no celular a cada tela aberta) faz o
-- segundo envio não gravar outro protocolo. O rastro de correção já deixa "envio" de fora (0024).
-- Para desfazer: DROP INDEX ux_protocolo_envio; ALTER TABLE protocolo DROP COLUMN envio;

ALTER TABLE protocolo ADD COLUMN envio uuid;
CREATE UNIQUE INDEX ux_protocolo_envio ON protocolo (fazenda_id, envio) WHERE envio IS NOT NULL;
