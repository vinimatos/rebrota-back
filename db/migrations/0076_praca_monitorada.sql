-- As praças que a área técnica acompanha: sem cotação pública do boi gordo há mais de três dias
-- (ServicoCotacao.DiasSemAtualizarPraca), a tela de Cotações avisa e abre o lançamento com a praça já preenchida. A
-- cotação delas é lançada à mão a partir do Agrolink, que não atualiza no fim de semana.
--
-- Uma linha por praça (uf + praca_chave, a mesma chave de cotacao_arroba e praca_localizacao), com o nome como aparece
-- no aviso e no lançamento. Para acompanhar outra:
-- INSERT INTO praca_monitorada (uf, praca_chave, praca) VALUES ('BA', 'itapetinga', 'Itapetinga');
--
-- Para desfazer: DROP TABLE praca_monitorada.

CREATE TABLE praca_monitorada (
  uf           char(2)     NOT NULL CHECK (uf ~ '^[A-Z]{2}$'),
  praca_chave  text        NOT NULL CHECK (praca_chave ~ '^[a-z0-9 ]+$'),
  praca        text        NOT NULL CHECK (length(btrim(praca)) BETWEEN 2 AND 80),
  criado_em    timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (uf, praca_chave)
);

INSERT INTO praca_monitorada (uf, praca_chave, praca) VALUES
  ('BA', 'feira de santana',       'Feira de Santana'),
  ('BA', 'alagoinhas',             'Alagoinhas'),
  ('BA', 'salvador',               'Salvador'),
  ('BA', 'santo antonio de jesus', 'Santo Antônio de Jesus');
