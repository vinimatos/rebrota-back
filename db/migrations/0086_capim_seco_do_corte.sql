-- Capim seco a partir do corte de 1 m² (só adições opcionais: nada é apagado, trocado de tipo ou regravado).
--
-- 1) O corte ganha, se a pessoa quiser, o peso seco em gramas, de uma de duas formas:
--    a) o capim do metro quadrado inteiro depois de seco (seco_m2_g);
--    b) uma amostra: o peso dela verde e depois de seca (amostra_verde_g e amostra_seca_g).
--    Corte sem peso seco fica como sempre foi (as três colunas vazias).
-- 2) A medida do capim de cada pasto (area_forragem) passa a dizer de onde veio: informada à mão (como sempre) ou do
--    corte, confirmada pela pessoa, com quantos cortes entraram na média. As medidas que já existem foram informadas à
--    mão: o valor padrão 'mao' vale para elas sem regravar a tabela.

ALTER TABLE corte_capim
  ADD COLUMN seco_m2_g       numeric(7, 1) CHECK (seco_m2_g > 0),
  ADD COLUMN amostra_verde_g numeric(7, 1) CHECK (amostra_verde_g > 0 AND amostra_verde_g <= 20000),
  ADD COLUMN amostra_seca_g  numeric(7, 1) CHECK (amostra_seca_g > 0),
  -- A amostra vai com os dois pesos, e a seca não pesa mais que a verde
  ADD CONSTRAINT ck_corte_capim_amostra
    CHECK ((amostra_verde_g IS NULL) = (amostra_seca_g IS NULL) AND (amostra_seca_g IS NULL OR amostra_seca_g <= amostra_verde_g)),
  -- O metro quadrado seco não pesa mais que o verde (peso_kg é o verde, em kg)
  ADD CONSTRAINT ck_corte_capim_seco_m2 CHECK (seco_m2_g IS NULL OR seco_m2_g <= peso_kg * 1000),
  -- Uma forma só
  ADD CONSTRAINT ck_corte_capim_uma_forma CHECK (seco_m2_g IS NULL OR amostra_verde_g IS NULL);

ALTER TABLE area_forragem
  ADD COLUMN origem text NOT NULL DEFAULT 'mao' CHECK (origem IN ('mao', 'corte')),
  -- Quantos cortes do mesmo dia entraram na média (só na medida que veio do corte)
  ADD COLUMN cortes smallint CHECK (cortes > 0),
  ADD CONSTRAINT ck_area_forragem_cortes CHECK ((origem = 'corte') = (cortes IS NOT NULL));
