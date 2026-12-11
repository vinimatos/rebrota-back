-- Aviso "Mais fotos do seu pasto" (notificacao.tipo = 'dois_satelites'): uma vez por fazenda, quando chega a primeira
-- foto boa do Landsat 8 ou 9. O script já manda o Landsat na escala do Sentinel-2; o produtor só fica sabendo que o app
-- junta as fotos de dois satélites e que, no tempo nublado, sai foto boa mais vezes. A chave única
-- (fazenda_id, chave) garante um aviso só.
--
-- Para desfazer: DELETE FROM notificacao WHERE tipo = 'dois_satelites'; e voltar o CHECK de 0043.

ALTER TABLE notificacao DROP CONSTRAINT notificacao_tipo_check;
ALTER TABLE notificacao ADD CONSTRAINT notificacao_tipo_check
  CHECK (tipo IN ('foto_nova', 'descanso_respondeu', 'nao_respondeu', 'chuva_forte', 'dois_satelites'));
