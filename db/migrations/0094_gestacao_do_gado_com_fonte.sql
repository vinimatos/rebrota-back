-- Gestação do gado com fonte oficial (Embrapa), no lugar dos 285 dias sem fonte da 0085.
--
-- 288 dias: a média de 287,5 dias medida pela Embrapa Pecuária Sudeste em 5.510 gestações de vacas Nelore e cruzadas
-- Tabapuã x Gir (Alencar et al., Peso ao parto, período de gestação e desempenho produtivo de vacas da raça Nelore e
-- cruzadas Tabapuã x Gir, Pesquisa Agropecuária Brasileira, 1995). Fica dentro dos 280 a 290 dias da Embrapa Gado de
-- Leite (Gado de leite: o produtor pergunta, a Embrapa responde, 3a ed., 2012), que diz que a gestação é mais longa nas
-- zebuínas, menor nas europeias e intermediária nas mestiças. O valor gravado na área técnica continua valendo.
--
-- Para desfazer: UPDATE parametro_pasto SET padrao = 285, fonte = NULL, provisorio = true WHERE chave = 'gestacao_bovino';

UPDATE parametro_pasto SET padrao = 288, provisorio = false,
  fonte = 'Embrapa Pecuária Sudeste (Alencar et al., Pesquisa Agropecuária Brasileira, 1995): 287,5 dias em 5.510 gestações de vacas Nelore e cruzadas Tabapuã x Gir. Embrapa Gado de Leite (Gado de leite: o produtor pergunta, a Embrapa responde, 2012): de 280 a 290 dias, mais longa nas zebuínas.'
WHERE chave = 'gestacao_bovino';
