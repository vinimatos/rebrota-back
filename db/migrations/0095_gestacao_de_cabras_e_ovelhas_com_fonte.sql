-- Gestação de cabras e ovelhas com fonte oficial (Embrapa). O número não muda: os 150 dias da 0085 ficam, agora com a
-- fonte e sem a marca de provisório.
--
-- Embrapa Semiárido (Nogueira et al., Manejo reprodutivo, em Voltolini (ed.), Produção de caprinos e ovinos no
-- Semiárido, 2011): a duração média da prenhez da cabra é de 145 a 151 dias e a da ovelha de 144 a 152 dias. Embrapa
-- Caprinos (Fonseca, Otimização da eficiência reprodutiva em caprinos e ovinos) faz as contas com 150 dias.
--
-- Para desfazer: UPDATE parametro_pasto SET fonte = NULL, provisorio = true WHERE chave IN ('gestacao_caprino', 'gestacao_ovino');

UPDATE parametro_pasto SET padrao = 150, provisorio = false,
  fonte = 'Embrapa Semiárido (Manejo reprodutivo, em Produção de caprinos e ovinos no Semiárido, 2011): a prenhez da cabra dura de 145 a 151 dias e a da ovelha de 144 a 152. Embrapa Caprinos (Fonseca, Otimização da eficiência reprodutiva em caprinos e ovinos): considera 150 dias.'
WHERE chave IN ('gestacao_caprino', 'gestacao_ovino');
