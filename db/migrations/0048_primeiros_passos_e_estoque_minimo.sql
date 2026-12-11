-- Primeiros passos da fazenda e estoque mínimo.
--
-- Primeiros passos: a situação de cada passo é calculada dos dados da fazenda (ServicoPrimeirosPassos); aqui fica só
-- o que o produtor diz e os dados não mostram: "os pastos estão certos" (confirmado) e "não uso isso" (nao_uso).
-- É preferência da fazenda, não lançamento: desfazer apaga a linha.
--
-- Estoque mínimo: o produtor diz, por produto (o mesmo par tipo + nome do estoque), abaixo de quantos kg quer ser
-- avisado. Um mínimo valendo por produto (índice único); muda no lugar e sai com cancelado_em, nunca DELETE.
--
-- Para desfazer: DROP TABLE racao_minimo; DROP TABLE passo_inicial;

CREATE TABLE passo_inicial (
  fazenda_id  uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  passo       text        NOT NULL CHECK (passo IN (
                'pastos', 'rebanho', 'pesagem', 'agua_do_lote', 'agua_guardada', 'comida', 'contagem_estoque', 'estoque_minimo',
                'custos_fixos', 'estruturas', 'comida_no_campo', 'saude', 'nota_do_corpo', 'pluviometro', 'equipe')),
  situacao    text        NOT NULL CHECK (situacao IN ('confirmado', 'nao_uso')),
  usuario_id  uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em   timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (fazenda_id, passo),
  -- Só os pastos se confirmam; "não uso isso" não vale para o que todo produtor precisa (pastos e rebanho)
  CHECK ((situacao = 'confirmado') = (passo = 'pastos')),
  CHECK (NOT (situacao = 'nao_uso' AND passo = 'rebanho'))
);

CREATE TABLE racao_minimo (
  id             bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id     uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  tipo           text        NOT NULL CHECK (tipo IN ('sal_mineral', 'proteinado', 'proteico_energetico', 'racao', 'silagem', 'palma', 'feno', 'capineira', 'outro')),
  nome           text        CHECK (nome IS NULL OR length(btrim(nome)) BETWEEN 1 AND 60),
  kg             numeric(12, 3) NOT NULL CHECK (kg > 0 AND kg <= 1000000),
  usuario_id     uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em      timestamptz NOT NULL DEFAULT now(),
  atualizado_em  timestamptz,
  atualizado_por uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  cancelado_em   timestamptz,
  cancelado_por  uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  CHECK ((atualizado_em IS NULL) = (atualizado_por IS NULL)),
  CHECK ((cancelado_em IS NULL) = (cancelado_por IS NULL))
);
-- O produto como o estoque junta (sem diferença de maiúscula ou espaço; sem nome vale o tipo)
CREATE UNIQUE INDEX ux_racao_minimo ON racao_minimo (fazenda_id, tipo, lower(btrim(coalesce(nome, '')))) WHERE cancelado_em IS NULL;

