-- Ureia na rebrota: o aviso direto vai só para o lote que come ureia, e o sistema precisa saber quem come.
--
-- 1. suplemento.tem_ureia: a resposta de "Tem ureia na mistura?" no sal mineral, no proteinado, no proteico energético e
--    na ração (sal ureado, proteinado da seca, mistura feita na fazenda). Verdadeiro: tem; falso: não tem; nulo: "não sei"
--    ou não respondeu (os registros de antes e os outros tipos). No "Outro", quem diz que é ureia é o nome.
-- 2. notificacao: o tipo 'ureia', o aviso no sino quando a chuva chega e o lote come ureia. É da fazenda toda (dono e
--    equipe), com a chave por lote e época das chuvas.
--
-- Para desfazer: DELETE FROM notificacao WHERE tipo = 'ureia'; e voltar o CHECK do tipo de 0100;
--                ALTER TABLE suplemento DROP COLUMN tem_ureia.

ALTER TABLE suplemento ADD COLUMN tem_ureia boolean;

ALTER TABLE notificacao DROP CONSTRAINT notificacao_tipo_check;
ALTER TABLE notificacao ADD CONSTRAINT notificacao_tipo_check
  CHECK (tipo IN ('foto_nova', 'descanso_respondeu', 'nao_respondeu', 'chuva_forte', 'dois_satelites', 'mercado', 'estoque',
                  'ureia'));
