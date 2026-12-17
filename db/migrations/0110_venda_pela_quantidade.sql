-- A venda combinada também pela quantidade (sem brinco) e com o valor fechado do lote todo ("vendi os 22 por R$ 80 mil").
-- O combinado da 0109 (forma do preço, descontos, parcelas) passa a valer para a venda pela quantidade: a venda com
-- forma_preco e sem venda_animal é a venda pela quantidade e peso médio. Só a forma nova muda aqui.
--
-- Para desfazer (antes de haver vendas com 'total'):
--   ALTER TABLE venda DROP CONSTRAINT venda_forma_preco_check,
--     ADD CONSTRAINT venda_forma_preco_check CHECK (forma_preco IN ('arroba_carcaca', 'arroba_viva', 'cabeca', 'quilo'));
ALTER TABLE venda DROP CONSTRAINT venda_forma_preco_check,
  ADD CONSTRAINT venda_forma_preco_check CHECK (forma_preco IN ('arroba_carcaca', 'arroba_viva', 'cabeca', 'quilo', 'total'));
