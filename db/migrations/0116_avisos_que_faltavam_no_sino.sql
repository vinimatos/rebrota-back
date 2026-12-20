-- Avisos que pedem ação e só apareciam quando a pessoa abria a tela: agora também no sino, uma vez por item.
--
-- 1. notificacao: os tipos novos
--    'dose_atrasada'  a próxima dose marcada passou do dia (uma vez por dose);
--    'sem_vacina'     lote de gado sem vacina lançada há mais de um ano (uma vez por lote e por última vacina);
--    'pasto_seco'     pasto muito mais seco que o normal do mês;
--    'represa_baixa'  represa com pouca água pela estimativa.
--    Estoque, chuva forte e pasto que não respondeu já tinham aviso e não se repetem.
--
-- 2. aviso_em_aberto: a situação que já foi avisada e ainda não passou (pasto seco, represa baixa). Enquanto a linha
--    existe, o sino não avisa de novo; ela sai quando o pasto volta ao normal ou a represa fica boa, e a próxima vez
--    que a situação voltar é um aviso novo (a chave da notificação leva o dia em que a situação começou).
--
-- Para desfazer: DROP TABLE aviso_em_aberto;
--                DELETE FROM notificacao WHERE tipo IN ('dose_atrasada', 'sem_vacina', 'pasto_seco', 'represa_baixa');
--                e voltar o CHECK do tipo de 0113.

ALTER TABLE notificacao DROP CONSTRAINT notificacao_tipo_check;
ALTER TABLE notificacao ADD CONSTRAINT notificacao_tipo_check
  CHECK (tipo IN ('foto_nova', 'descanso_respondeu', 'nao_respondeu', 'chuva_forte', 'dois_satelites', 'mercado', 'estoque',
                  'ureia', 'dose_atrasada', 'sem_vacina', 'pasto_seco', 'represa_baixa'));

CREATE TABLE aviso_em_aberto (
  fazenda_id  uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  -- Ex.: 'pasto-seco:{area}', 'represa-baixa:{represa}'
  item        text        NOT NULL CHECK (length(item) BETWEEN 1 AND 200),
  desde       date        NOT NULL,
  PRIMARY KEY (fazenda_id, item)
);
