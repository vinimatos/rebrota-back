-- Parâmetros do pasto com fonte oficial (Embrapa), no lugar dos provisórios da 0085.
--
-- O padrão do catálogo é o valor de quem nunca gravou outro na área técnica (o valor gravado continua valendo).
--   Consumo do dia, gado (bezerro a touro): 2,7% do peso vivo. Uma unidade animal de 450 kg come cerca de 12 kg de
--     matéria seca por dia (Leite e Cavalcante, Nutrição de caprinos e ovinos em pastejo, Embrapa Caprinos, 2005,
--     citando Leite e Mesquita, 1988); a Circular Técnica 46 da Embrapa Cerrados (Braga et al., 2020) usa de 2,5% a 3%.
--   Consumo do dia, cabras e ovelhas (cabrito a carneiro): 4,8% do peso vivo. Os mesmos 12 kg de matéria seca da unidade
--     animal servem a cerca de 250 kg de cabras ou ovelhas (Leite e Cavalcante, 2005).
--   Misto e outros: ficam em 2,5%, provisórios (a espécie não é conhecida).
--   Fator de uso do capim: pasto 45% (extensivo) e piquete 50% (semi-intensivo, pastejo rotacionado), Tabela 5 da
--     Circular Técnica 46 (Embrapa Cerrados, 2020); caatinga 60%, a utilização máxima da forragem disponível da
--     Circular Técnica 34 (Silva, Araújo Filho e Sousa, Embrapa Caprinos, 2007).
--
-- Para desfazer: UPDATE parametro_pasto SET padrao = 2.5 (consumo) ou 50 (uso), fonte = NULL, provisorio = true.

UPDATE parametro_pasto SET padrao = 2.7, provisorio = false,
  fonte = 'Embrapa Caprinos (Leite e Cavalcante, Nutrição de caprinos e ovinos em pastejo, 2005): 1 unidade animal de 450 kg come cerca de 12 kg de matéria seca por dia. Embrapa Cerrados (Circular Técnica 46, 2020): de 2,5% a 3%.'
WHERE chave IN ('consumo_pct_pv_bezerro', 'consumo_pct_pv_garrote', 'consumo_pct_pv_novilha', 'consumo_pct_pv_vaca',
                'consumo_pct_pv_boi', 'consumo_pct_pv_touro');

UPDATE parametro_pasto SET padrao = 4.8, provisorio = false,
  fonte = 'Embrapa Caprinos (Leite e Cavalcante, Nutrição de caprinos e ovinos em pastejo, 2005): os 12 kg de matéria seca por dia de 1 unidade animal servem a cerca de 250 kg de cabras ou ovelhas.'
WHERE chave IN ('consumo_pct_pv_cabrito', 'consumo_pct_pv_cabra', 'consumo_pct_pv_bode', 'consumo_pct_pv_borrego',
                'consumo_pct_pv_ovelha', 'consumo_pct_pv_carneiro');

UPDATE parametro_pasto SET padrao = 45, provisorio = false,
  fonte = 'Embrapa Cerrados (Circular Técnica 46, Braga et al., 2020, Tabela 5): o gado aproveita 45% do capim no pasto extensivo.'
WHERE chave = 'fator_uso_pasto';

UPDATE parametro_pasto SET padrao = 50, provisorio = false,
  fonte = 'Embrapa Cerrados (Circular Técnica 46, Braga et al., 2020, Tabela 5): o gado aproveita 50% do capim no pasto semi-intensivo.'
WHERE chave = 'fator_uso_piquete';

UPDATE parametro_pasto SET padrao = 60, provisorio = false,
  fonte = 'Embrapa Caprinos (Circular Técnica 34, Silva, Araújo Filho e Sousa, 2007): usar no máximo 60% da forragem disponível da caatinga.'
WHERE chave = 'fator_uso_caatinga';
