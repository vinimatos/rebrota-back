-- Manutenção (etapa 1 da quantidade): um cadastro de estrutura vale por um grupo num pasto ("12 cochos de tonel no Pasto
-- da Represa"), não mais por uma peça só. Cada tipo se mede do seu jeito:
--   cocho: quantos e o comprimento de cada um (metros); bebedouro: quantos e os litros de cada um;
--   porteira, colchete e outra: quantos; cerca: quantos metros tem (não se conta cerca em unidades);
--   bomba, poço, cisterna, caixa d'água e água encanada: um por cadastro (cada um tem nível, conserto e história).
-- O que já está cadastrado passa a valer 1, sem medida.
--
-- Para desfazer: ALTER TABLE estrutura DROP CONSTRAINT ck_estrutura_quantidade_tipo, DROP CONSTRAINT ck_estrutura_comprimento_tipo,
--                DROP CONSTRAINT ck_estrutura_litros_tipo, DROP CONSTRAINT ck_estrutura_extensao_tipo,
--                DROP COLUMN quantidade, DROP COLUMN comprimento_m, DROP COLUMN litros_cada, DROP COLUMN extensao_m;

ALTER TABLE estrutura
  ADD COLUMN quantidade    integer      NOT NULL DEFAULT 1 CHECK (quantidade BETWEEN 1 AND 9999),
  -- Cocho: o comprimento de CADA um (o total é este vezes a quantidade)
  ADD COLUMN comprimento_m numeric(5,2) CHECK (comprimento_m IS NULL OR comprimento_m BETWEEN 0.2 AND 50),
  -- Bebedouro: os litros de CADA um
  ADD COLUMN litros_cada   integer      CHECK (litros_cada IS NULL OR litros_cada BETWEEN 10 AND 100000),
  -- Cerca: os metros dela toda
  ADD COLUMN extensao_m    integer      CHECK (extensao_m IS NULL OR extensao_m BETWEEN 1 AND 1000000);

-- Cada medida só no tipo que a usa (a mesma regra de RotulosManutencao)
ALTER TABLE estrutura
  ADD CONSTRAINT ck_estrutura_quantidade_tipo  CHECK (quantidade = 1 OR tipo IN ('cocho', 'bebedouro', 'porteira', 'colchete', 'outro')),
  ADD CONSTRAINT ck_estrutura_comprimento_tipo CHECK (comprimento_m IS NULL OR tipo = 'cocho'),
  ADD CONSTRAINT ck_estrutura_litros_tipo      CHECK (litros_cada IS NULL OR tipo = 'bebedouro'),
  ADD CONSTRAINT ck_estrutura_extensao_tipo    CHECK (extensao_m IS NULL OR tipo = 'cerca');
