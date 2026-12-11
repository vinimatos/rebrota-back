-- Consumo do dia do lote misto e de "outros" (a espécie não é conhecida): de 2,5% (sem fonte, 0085) para 2,7% do peso
-- vivo, a taxa da unidade animal da Embrapa: 1 unidade animal de 450 kg come cerca de 12 kg de matéria seca por dia
-- (Leite e Cavalcante, Nutrição de caprinos e ovinos em pastejo, Embrapa Caprinos, 2005), a mesma do gado na 0092.
-- Continua provisório: cabras e ovelhas no lote comem mais (4,8%), e o técnico pode gravar outro valor na área técnica.
--
-- Para desfazer: UPDATE parametro_pasto SET padrao = 2.5, fonte = NULL WHERE chave IN ('consumo_pct_pv_misto', 'consumo_pct_pv_outro');

UPDATE parametro_pasto SET padrao = 2.7, provisorio = true,
  fonte = 'Embrapa Caprinos (Leite e Cavalcante, Nutrição de caprinos e ovinos em pastejo, 2005): 1 unidade animal de 450 kg come cerca de 12 kg de matéria seca por dia. Lote sem a espécie: a taxa da unidade animal, provisória (cabras e ovelhas comem mais, 4,8%).'
WHERE chave IN ('consumo_pct_pv_misto', 'consumo_pct_pv_outro');
