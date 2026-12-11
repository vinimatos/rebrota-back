-- Lote misto: junta categorias (ex.: vacas com bezerro ao pé). A categoria continua uma só por lote,
-- para as contas não misturarem pesos; "misto" deixa o produtor cadastrar o lote como ele é.
ALTER TABLE lote DROP CONSTRAINT lote_categoria_check;
ALTER TABLE lote ADD CONSTRAINT lote_categoria_check
  CHECK (categoria IN ('bezerro', 'garrote', 'novilha', 'vaca', 'boi', 'touro', 'misto', 'outro'));
