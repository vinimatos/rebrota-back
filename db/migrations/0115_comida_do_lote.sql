-- O que o lote come, perguntado ao produtor: a pergunta de um toque ("O que os Garrotes comem no cocho hoje?") no lugar
-- do "Lance o que o lote come", e a troca combinada ("Quando a ração acabar, os Garrotes passam para o proteico?").
--
-- 1. lote.so_pasto_desde: o produtor respondeu "Nada no cocho, só pasto". O lote sai do "falta lançar". Começar a dar
--    qualquer coisa no "O que ele come" apaga a resposta (o lote passou a comer no cocho).
-- 2. lote_troca_de_comida: a troca combinada para quando a comida de agora (depois_de) acabar. Guarda o que o lote vai
--    comer (tipo, nome, kg por animal, preço e ureia, copiados do que o outro lote come; o saco do lote todo não, porque
--    o outro lote tem outro tamanho), para a conta mostrar os dias com o lote comendo também e para o app perguntar,
--    quando a comida de agora acabar, se a troca já foi feita.
--    Sem tipo: o produtor disse que não troca (a pergunta não volta). feita_em: a troca foi lançada (o registro novo
--    está em suplemento). perguntar_a_partir: "Ainda não" adia a pergunta de quando acabou.
--
-- Para desfazer: DROP TABLE lote_troca_de_comida; ALTER TABLE lote DROP COLUMN so_pasto_desde.

ALTER TABLE lote ADD COLUMN so_pasto_desde date;

CREATE TABLE lote_troca_de_comida (
  id                 bigint        GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  lote_id            uuid          NOT NULL REFERENCES lote (id) ON DELETE CASCADE,
  depois_de          bigint        NOT NULL UNIQUE REFERENCES suplemento (id) ON DELETE CASCADE,
  tipo               text          CHECK (tipo IS NULL OR tipo IN ('sal_mineral', 'proteinado', 'proteico_energetico', 'racao', 'silagem',
                                                                 'palma', 'feno', 'capineira', 'outro')),
  nome               text          CHECK (nome IS NULL OR length(btrim(nome)) BETWEEN 1 AND 60),
  kg_dia_por_animal  numeric(7, 3) CHECK (kg_dia_por_animal IS NULL OR (kg_dia_por_animal > 0 AND kg_dia_por_animal <= 200)),
  preco_kg           numeric(10, 2) CHECK (preco_kg IS NULL OR preco_kg >= 0),
  tem_ureia          boolean,
  perguntar_a_partir date          NOT NULL,
  feita_em           date,
  criado_em          timestamptz   NOT NULL DEFAULT now(),
  CHECK ((tipo IS NULL) = (kg_dia_por_animal IS NULL)),
  CHECK (feita_em IS NULL OR tipo IS NOT NULL)
);
CREATE INDEX ix_troca_de_comida_lote ON lote_troca_de_comida (lote_id);
