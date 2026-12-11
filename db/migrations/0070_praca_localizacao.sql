-- Onde fica cada praça de cotação, para o produtor ver o preço da arroba das praças mais perto da fazenda (venda e
-- simulador), com a distância em km calculada aqui no banco (do ponto da praça até a fazenda desenhada).
--
-- Uma linha por praça (uf + praca_chave, a mesma chave de cotacao_arroba). O ponto é o centro da cidade, em
-- EPSG:4674. Praça nova (a SEAGRI-BA começou a publicar outra, ou alguém lançou à mão) fica sem ponto até a área
-- técnica completar: aparece para o produtor sem a distância, no fim da lista. Corrigir o ponto grava quem e quando.
--
-- Para desfazer: DROP TABLE praca_localizacao.

CREATE TABLE praca_localizacao (
  uf            char(2)     NOT NULL CHECK (uf ~ '^[A-Z]{2}$'),
  praca_chave   text        NOT NULL CHECK (praca_chave ~ '^[a-z0-9 ]+$'),
  -- Ponto dentro do Brasil (com folga): latitude de -34 a 6, longitude de -74 a -28
  geom          geometry(Point, 4674) NOT NULL
                CHECK (ST_Y(geom) BETWEEN -34 AND 6 AND ST_X(geom) BETWEEN -74 AND -28),
  atualizado_em timestamptz NOT NULL DEFAULT now(),
  -- Nulo: veio nesta migration
  atualizado_por uuid       REFERENCES usuario (id) ON DELETE RESTRICT,
  PRIMARY KEY (uf, praca_chave)
);

-- As praças da SEAGRI-BA e as que já têm cotação lançada (centro da cidade, longitude e latitude)
INSERT INTO praca_localizacao (uf, praca_chave, geom)
SELECT uf, chave, ST_SetSRID(ST_MakePoint(lon, lat), 4674)
FROM (VALUES
  ('BA', 'feira de santana',        -38.9663, -12.2664),
  ('BA', 'alagoinhas',              -38.4192, -12.1356),
  ('BA', 'salvador',                -38.5014, -12.9714),
  ('BA', 'santo antonio de jesus',  -39.2614, -12.9689),
  ('BA', 'jequie',                  -40.0853, -13.8577),
  ('BA', 'itapetinga',              -40.2478, -15.2486),
  ('BA', 'vitoria da conquista',    -40.8394, -14.8661),
  ('BA', 'itabuna',                 -39.2781, -14.7876),
  ('BA', 'eunapolis',               -39.5822, -16.3775),
  ('BA', 'teixeira de freitas',     -39.7419, -17.5399),
  ('BA', 'barreiras',               -44.9900, -12.1528),
  ('BA', 'luis eduardo magalhaes',  -45.7866, -12.0956),
  ('BA', 'juazeiro',                -40.5033,  -9.4122),
  ('SP', 'sao paulo',               -46.6333, -23.5505)
) AS p (uf, chave, lon, lat);
