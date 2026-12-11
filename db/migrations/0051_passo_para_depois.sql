-- Primeiros passos: "Fazer depois". Um passo que o produtor não consegue fazer agora (a água do lote sem a represa certa
-- na lista, por exemplo) travava o cartão da visão geral, que mostra um passo de cada vez. Agora ele pode deixar o passo
-- para depois: o passo continua faltando (não conta como feito), mas o próximo passo pula ele até os outros acabarem.
-- Vale para qualquer passo; "confirmado" continua só nos pastos e "não uso isso" continua recusado nos pastos e no
-- rebanho.
--
-- Para desfazer: DELETE FROM passo_inicial WHERE situacao = 'depois'; e voltar as duas regras de 0048
--                (situacao IN ('confirmado', 'nao_uso') e (situacao = 'confirmado') = (passo = 'pastos')).

ALTER TABLE passo_inicial DROP CONSTRAINT passo_inicial_situacao_check;
ALTER TABLE passo_inicial ADD CONSTRAINT passo_inicial_situacao_check CHECK (situacao IN ('confirmado', 'nao_uso', 'depois'));

-- Antes: (situacao = 'confirmado') = (passo = 'pastos'), que também barrava "não uso" nos pastos. Os pastos agora
-- podem ficar para depois, então a regra se divide em duas.
ALTER TABLE passo_inicial DROP CONSTRAINT passo_inicial_check;
ALTER TABLE passo_inicial ADD CONSTRAINT ck_passo_inicial_confirmado CHECK (situacao <> 'confirmado' OR passo = 'pastos');
ALTER TABLE passo_inicial ADD CONSTRAINT ck_passo_inicial_pastos_nao_uso CHECK (NOT (situacao = 'nao_uso' AND passo = 'pastos'));
