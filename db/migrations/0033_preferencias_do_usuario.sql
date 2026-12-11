-- Preferências da pessoa (tela "Minha conta"), gravadas no banco para valer em todos os aparelhos dela:
-- - tema_escuro: as telas abrem no tema escuro, inclusive as do produtor (que, sem isso, ficam claras para ler no sol).
-- - notificacoes: quer receber avisos do app no celular. Por enquanto só a escolha; o envio vem depois.
-- Para desfazer: ALTER TABLE usuario DROP COLUMN tema_escuro, DROP COLUMN notificacoes;

ALTER TABLE usuario
  ADD COLUMN tema_escuro  boolean NOT NULL DEFAULT false,
  ADD COLUMN notificacoes boolean NOT NULL DEFAULT false;
