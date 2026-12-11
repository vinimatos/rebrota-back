-- Segunda previsão do tempo: a do Instituto de Meteorologia da Noruega (MET Norway, a mesma do Yr), além da Open-Meteo.
-- A do MET olha a região com mais detalhe (cerca de 9 km) e é atualizada 4 vezes por dia, mas vai só até uns 10 dias;
-- a Open-Meteo continua para os dias 10 a 16, para a evaporação e para a tendência dos meses. As duas ficam guardadas
-- lado a lado (a fonte já está na chave): o Core compara o que cada uma previu na véspera com a chuva medida na fazenda e
-- usa nos primeiros dias a que mais acerta ali (ServicoPrevisaoDoTempo). A previsão do MET é buscada só com a
-- identificação do app configurada (Previsao:Contato), como os termos dele pedem.
-- Para desfazer (antes de haver previsões do MET gravadas):
--   DELETE FROM previsao_chuva WHERE fonte = 'met_norway';
--   ALTER TABLE previsao_chuva DROP CONSTRAINT previsao_chuva_fonte_check,
--     ADD CONSTRAINT previsao_chuva_fonte_check CHECK (fonte = 'open_meteo_ecmwf');
--   DROP INDEX ix_previsao_fonte_recente;

ALTER TABLE previsao_chuva DROP CONSTRAINT previsao_chuva_fonte_check,
  ADD CONSTRAINT previsao_chuva_fonte_check CHECK (fonte IN ('open_meteo_ecmwf', 'met_norway'));

-- A previsão mais recente de cada fonte (e quando foi buscada, para o MET ser pedido de novo só a cada 6 horas)
CREATE INDEX ix_previsao_fonte_recente ON previsao_chuva (fazenda_id, fonte, emitida_em DESC);
