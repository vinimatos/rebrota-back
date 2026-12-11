-- A média do boi gordo por estado (AgroDoc AI, consulta pública sem chave) entra como a terceira busca automática do
-- dia, ao lado da SEAGRI-BA e da bolsa. As cotações vão para cotacao_arroba como as da SEAGRI (origem 'automatica',
-- fonte 'AgroDoc AI'); aqui só a rodada ganha o código da fonte.
ALTER TABLE cotacao_busca DROP CONSTRAINT cotacao_busca_fonte_check;
ALTER TABLE cotacao_busca ADD CONSTRAINT cotacao_busca_fonte_check CHECK (fonte IN ('seagri_ba', 'b3_boi_futuro', 'agrodoc'));
