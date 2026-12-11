-- Estoque de ração da fazenda: as compras (quanto e quanto custou) e as contagens do produtor. O estoque de hoje
-- é conta (última contagem + compras − o que os lotes comem, pelo "O que ele come"), feita na regra (ServicoEstoque).
-- O produto é o tipo + o nome (o mesmo par que o lote come); sem nome, vale o tipo.

CREATE TABLE racao_compra (
  id          bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id  uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  tipo        text        NOT NULL CHECK (tipo IN ('sal_mineral', 'proteinado', 'proteico_energetico', 'racao', 'silagem', 'palma', 'outro')),
  nome        text        CHECK (nome IS NULL OR length(btrim(nome)) BETWEEN 1 AND 60),
  kg          numeric(12, 3) NOT NULL CHECK (kg > 0 AND kg <= 1000000),
  valor       numeric(12, 2) NOT NULL CHECK (valor >= 0 AND valor <= 100000000),
  data        date        NOT NULL,
  usuario_id  uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em   timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX ix_racao_compra_fazenda ON racao_compra (fazenda_id, data DESC, id DESC);

-- "Contei o estoque": quanto tinha de verdade naquele dia (a conta recomeça dali)
CREATE TABLE racao_contagem (
  id          bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id  uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  tipo        text        NOT NULL CHECK (tipo IN ('sal_mineral', 'proteinado', 'proteico_energetico', 'racao', 'silagem', 'palma', 'outro')),
  nome        text        CHECK (nome IS NULL OR length(btrim(nome)) BETWEEN 1 AND 60),
  kg          numeric(12, 3) NOT NULL CHECK (kg >= 0 AND kg <= 1000000),
  data        date        NOT NULL,
  usuario_id  uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em   timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX ix_racao_contagem_fazenda ON racao_contagem (fazenda_id, data DESC, id DESC);
