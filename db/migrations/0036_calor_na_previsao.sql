-- Calor no gado (entrega 4): a previsão diária da Open-Meteo passa a trazer a temperatura máxima e a umidade
-- mínima do dia, para o índice de temperatura e umidade (ITU) que a regra do Core calcula. Opcionais: previsão
-- antiga, ou dia em que o modelo não manda o valor, fica sem aviso de calor.
-- Para desfazer: ALTER TABLE previsao_chuva DROP COLUMN temperatura_max, DROP COLUMN umidade_min;

ALTER TABLE previsao_chuva
  ADD COLUMN temperatura_max numeric(4, 1) CHECK (temperatura_max IS NULL OR temperatura_max BETWEEN -30 AND 60),
  ADD COLUMN umidade_min     integer       CHECK (umidade_min IS NULL OR umidade_min BETWEEN 0 AND 100);
