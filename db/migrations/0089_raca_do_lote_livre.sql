-- A raça do lote deixa de ser uma lista fechada (só Sindi, Guzerá e Girolando nos bovinos): o produtor escolhe uma das
-- sugestões da tela ou escreve a que tem (Nelore, Angus, mestiço...), como já faz na raça do animal. Grava-se o nome
-- como aparece na tela; o que já estava gravado em código vira o nome.
ALTER TABLE lote_detalhe DROP CONSTRAINT lote_detalhe_raca_check;

UPDATE lote_detalhe SET raca = CASE raca
    WHEN 'sindi' THEN 'Sindi'
    WHEN 'guzera' THEN 'Guzerá'
    WHEN 'girolando' THEN 'Girolando'
    WHEN 'santa_ines' THEN 'Santa Inês'
    WHEN 'morada_nova' THEN 'Morada Nova'
    WHEN 'anglo_nubiana' THEN 'Anglo-Nubiana'
    WHEN 'outra' THEN 'Outra ou misturada'
    ELSE raca END
WHERE raca IS NOT NULL;

ALTER TABLE lote_detalhe ADD CONSTRAINT lote_detalhe_raca_check
  CHECK (raca IS NULL OR (length(btrim(raca)) BETWEEN 1 AND 60 AND raca = btrim(raca)));
