-- Capim pela altura: o produtor mede o capim do pasto do jeito dele (até onde chega no corpo e quanto do chão cobre),
-- e o app transforma em quilos de capim seco por tarefa para a conta da lotação (só adições: nada é apagado ou regravado).
--
-- 1) Dois parâmetros do pasto (grupo estimativa), com a fonte, provisórios até o responsável validar:
--    a massa de capim seco sobe cerca de 111 kg por hectare a cada centímetro de altura, a partir de 177 kg por hectare.
--    Vêm da regressão de todas as amostras do Boletim de Pesquisa 191 da Embrapa Cerrados (Barioni et al., 2007, Tabela 2):
--    altura (cm) = 0,009 x massa (kg/ha de MS) - 1,59, R² = 0,71, em pastos de Brachiaria brizantha cv. Marandu, cortados
--    rente ao chão. Conferido com o capim-buffel no Semiárido: 10 a 15 cm de resíduo correspondem a 1.000 a 1.500 kg/ha
--    de matéria seca (Embrapa Semiárido, Documentos 313, 2023, citando Oliveira et al., 1999), cerca de 100 kg/ha por cm.
--    Provisórios porque a medida é de braquiária no Cerrado: o técnico ajusta na área técnica.
-- 2) A medida do capim (area_forragem) ganha a origem 'altura', com o que a pessoa escolheu: a altura pelo corpo (rente
--    ao chão, tornozelo, canela, joelho, cintura), quanto do chão o capim cobre (pouca, metade, quase toda) e se está
--    verde, meio seco ou seco. kg_seco_tarefa guarda a ponta de baixo da estimativa (é a que a conta usa) e kg_ate, a de
--    cima. As faixas de centímetros de cada altura e de cada cobertura ficam no Core (ServicoCapimPelaAltura).
--
-- Para desfazer: DELETE FROM parametro_pasto_valor WHERE chave LIKE 'capim_altura_%';
--                DELETE FROM parametro_pasto WHERE chave LIKE 'capim_altura_%';
--                UPDATE area_forragem SET cancelado_em = now() ... WHERE origem = 'altura' (nunca apagar), e então
--                ALTER TABLE area_forragem DROP CONSTRAINT ck_area_forragem_altura, DROP COLUMN altura, DROP COLUMN cobertura,
--                DROP COLUMN estado, DROP COLUMN kg_ate (só sem medidas pela altura).

INSERT INTO parametro_pasto (chave, grupo, nome, unidade, padrao, minimo, maximo, fonte, provisorio, ordem) VALUES
('capim_altura_kg_ha_cm', 'estimativa', 'Capim pela altura: kg de capim seco por hectare a cada centímetro', 'kg/ha por cm',
 111, 30, 300,
 'Embrapa Cerrados (Boletim de Pesquisa 191, Barioni et al., 2007, Tabela 2): altura = 0,009 x massa - 1,59 (R² 0,71), braquiária. Embrapa Semiárido (Documentos 313, 2023): buffel com 10 a 15 cm tem 1.000 a 1.500 kg/ha.',
 true, 20),
('capim_altura_kg_ha_base', 'estimativa', 'Capim pela altura: kg de capim seco por hectare na altura zero', 'kg/ha',
 177, 0, 1500,
 'Embrapa Cerrados (Boletim de Pesquisa 191, Barioni et al., 2007, Tabela 2): altura = 0,009 x massa - 1,59 (R² 0,71), braquiária cortada rente ao chão.',
 true, 21);

ALTER TABLE area_forragem
  DROP CONSTRAINT area_forragem_origem_check,
  ADD CONSTRAINT area_forragem_origem_check CHECK (origem IN ('mao', 'corte', 'altura')),
  ADD COLUMN altura    text CHECK (altura IN ('rente_ao_chao', 'tornozelo', 'canela', 'joelho', 'cintura')),
  ADD COLUMN cobertura text CHECK (cobertura IN ('pouca', 'metade', 'quase_toda')),
  ADD COLUMN estado    text CHECK (estado IN ('verde', 'meio_seco', 'seco')),
  -- A ponta de cima da estimativa pela altura (a de baixo fica em kg_seco_tarefa)
  ADD COLUMN kg_ate    numeric(8, 1) CHECK (kg_ate <= 100000),
  ADD CONSTRAINT ck_area_forragem_kg_ate CHECK (kg_ate IS NULL OR kg_ate >= kg_seco_tarefa),
  -- A medida pela altura leva tudo o que a pessoa escolheu e a faixa; as outras não levam nada disso
  ADD CONSTRAINT ck_area_forragem_altura CHECK (
    (origem = 'altura') = (altura IS NOT NULL AND cobertura IS NOT NULL AND estado IS NOT NULL AND kg_ate IS NOT NULL)
    AND (origem = 'altura' OR (altura IS NULL AND cobertura IS NULL AND estado IS NULL AND kg_ate IS NULL)));
