-- Simulador "E se..." (Entrega 5): o cenário que o produtor quis guardar, para comparar depois com o que aconteceu.
-- Simular não grava nada na fazenda; só o cenário guardado fica aqui: as premissas (o endereço da simulação, que a
-- refaz com os números do dia) e o resumo do que a conta disse naquele dia. Sai da lista com cancelado_em.
--
-- Para desfazer: DROP TABLE cenario.

CREATE TABLE cenario (
  id             bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id     uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  consulta       text        NOT NULL CHECK (char_length(consulta) BETWEEN 1 AND 1000),
  resumo         text        NOT NULL CHECK (char_length(resumo) BETWEEN 1 AND 2000),
  usuario_id     uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em      timestamptz NOT NULL DEFAULT now(),
  cancelado_em   timestamptz
);
CREATE INDEX ix_cenario_fazenda ON cenario (fazenda_id, criado_em DESC) WHERE cancelado_em IS NULL;
