-- Confinamento (etapa 8): o comparador "vender × segurar no pasto × confinar".
--
-- O comparador precisa do ganho do lote no pasto durante a seca quando o lote não tem pesagem recente: um parâmetro novo
-- no catálogo (desempenho), com padrão zero (o documento: na seca o pasto não sustenta ganho; aprox., o zootecnista
-- confere). Aceita valor negativo: o lote que perde peso no pasto.
--
-- Para desfazer: DELETE FROM parametro_confinamento WHERE chave = 'gmd_pasto_seca' (sem valores gravados para ela).

INSERT INTO parametro_confinamento (chave, grupo, nome, unidade, padrao, minimo, maximo, fonte, a_validar, ordem) VALUES
('gmd_pasto_seca', 'desempenho', 'Ganho no pasto na seca (lote sem pesagem recente)', 'kg/dia', 0, -1, 1.5,
 'Documento (na seca o pasto não sustenta ganho; aprox.)', true, 170);
