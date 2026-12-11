-- Ajustes do painel do produtor para o primeiro teste em campo.

-- ------------------------------------------------------------------ área em tarefas da planta
-- O cálculo do desenho (ST_Area) difere um pouco da planta do técnico (329,8 × 329,5 tarefas).
-- Preenchida, a tela do produtor mostra a área da planta; vazia, mostra a calculada arredondada.
ALTER TABLE fazenda ADD COLUMN area_tarefas_informada numeric(12, 1)
  CHECK (area_tarefas_informada IS NULL OR area_tarefas_informada > 0);
ALTER TABLE area ADD COLUMN area_tarefas_informada numeric(12, 1)
  CHECK (area_tarefas_informada IS NULL OR area_tarefas_informada > 0);

-- ------------------------------------------------------------------ nome do produtor × nome do desenho
-- "nome" é o que o produtor vê e pode ser trocado ("Área aberta" → "Manga de baixo"). "nome_original"
-- é o nome dado na importação do KML (Área aberta, Caatinga, nome do piquete): é por ele que um novo
-- KML troca o desenho da área certa e que as zonas do script (area_aberta, caatinga) acham a área.
ALTER TABLE area ADD COLUMN nome_original text;
UPDATE area SET nome_original = nome;
ALTER TABLE area ALTER COLUMN nome_original SET NOT NULL;
CREATE UNIQUE INDEX ux_area_nome_original ON area (fazenda_id, lower(nome_original));

-- ------------------------------------------------------------------ foto do retorno de campo
-- Guardada no banco (não no disco do contêiner, que some a cada publicação). O navegador reduz a foto
-- antes de enviar; o limite aqui é a trava final.
CREATE TABLE retorno_foto (
  retorno_id  bigint      PRIMARY KEY REFERENCES retorno_campo (id) ON DELETE CASCADE,
  tipo        text        NOT NULL CHECK (tipo IN ('image/jpeg', 'image/png', 'image/webp', 'image/heic', 'image/heif')),
  conteudo    bytea       NOT NULL CHECK (octet_length(conteudo) BETWEEN 1 AND 8388608),
  criado_em   timestamptz NOT NULL DEFAULT now()
);

-- Um retorno por pessoa, área e dia: mudar a resposta no mesmo dia altera o registro do dia
CREATE INDEX ix_retorno_usuario ON retorno_campo (usuario_id, area_id, data DESC, id DESC);
