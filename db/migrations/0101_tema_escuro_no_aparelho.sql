-- O tema escuro sai do banco: a escolha passa a ficar no aparelho (no navegador, como o modo escuro do Tailwind), sem
-- ir à API. Cada aparelho tem o seu tema: o celular no sol pode seguir claro e o computador do escritório, escuro.
-- Quem tinha escolhido o escuro marca de novo em "Minha conta" (uma vez em cada aparelho).
-- Para desfazer: ALTER TABLE usuario ADD COLUMN tema_escuro boolean NOT NULL DEFAULT false;

ALTER TABLE usuario DROP COLUMN tema_escuro;
