-- Evaporação de referência (ET0, FAO-56) na previsão diária da Open-Meteo (item 11): quanto o sol, o vento e o ar seco tiram
-- da terra e da água por dia, em mm. Só mostrada na aba Chuva, como previsão; a conta das represas continua com a perda de
-- 5 a 8 mm por dia da configuração (trocar por esta exige comparar com as medições das represas antes).
-- Opcional: previsão antiga, ou dia sem o valor, fica sem.
-- Para desfazer: ALTER TABLE previsao_chuva DROP COLUMN et0_mm;

ALTER TABLE previsao_chuva ADD COLUMN et0_mm numeric(4, 1) CHECK (et0_mm IS NULL OR et0_mm BETWEEN 0 AND 30);
