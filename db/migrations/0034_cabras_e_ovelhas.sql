-- Cabras e ovelhas no Rebanho: categorias de caprinos (cabrito, cabra, bode) e de ovinos (borrego, ovelha, carneiro),
-- para quem cria no sertão. A espécie sai da categoria (Especie() no Core); a UA continua pelo peso vivo
-- (quantidade × peso ÷ 450 kg), que já vale para animal pequeno.
-- Para desfazer (só sem lote dessas categorias): volte a lista de 0010_lote_misto.sql.

ALTER TABLE lote DROP CONSTRAINT lote_categoria_check;
ALTER TABLE lote ADD CONSTRAINT lote_categoria_check
  CHECK (categoria IN ('bezerro', 'garrote', 'novilha', 'vaca', 'boi', 'touro',
                       'cabrito', 'cabra', 'bode', 'borrego', 'ovelha', 'carneiro',
                       'misto', 'outro'));
