-- Fundo que não se usa nas cisternas e caixas d'água (Fase A, entrega 2). A bomba ou a torneira não puxam até a última
-- gota, e o fundo costuma ter sujeira: essa parte sai da conta de dias da autonomia. Em % da capacidade, informado pelo
-- produtor; nulo = não informado (a conta usa tudo, como antes).
-- A represa já tem a sua reserva pela profundidade mínima útil (Represa:ProfundidadeMinimaUtilM, 0,3 m).
-- Para desfazer: ALTER TABLE estrutura DROP COLUMN fundo_pct;

ALTER TABLE estrutura ADD COLUMN fundo_pct smallint CHECK (fundo_pct IS NULL OR fundo_pct BETWEEN 0 AND 90);
