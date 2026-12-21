-- A média mensal da arroba do boi gordo de cada estado, para o "Mercado do boi" mostrar como o preço andou em vários
-- anos (o gráfico da praça mostra só 12 meses). É uma referência pública, de todos: não tem fazenda. Um preço por
-- estado, categoria e mês; a fonte vai em cada linha, para a atribuição na tela.
--
-- Os meses novos chegam pelo job local das cotações, direto no banco (contrato em docs/cotacoes-pelo-job.md): grava
-- com ON CONFLICT (uf, categoria, ano, mes) DO UPDATE, porque a média do mês corrente muda até o mês fechar.
--
-- Para desfazer: DROP TABLE media_mensal_estado.
CREATE TABLE media_mensal_estado (
  uf         char(2)        NOT NULL CHECK (uf ~ '^[A-Z]{2}$'),
  categoria  text           NOT NULL CHECK (categoria IN ('boi_gordo', 'vaca_gorda', 'novilha_gorda')),
  ano        smallint       NOT NULL CHECK (ano BETWEEN 2000 AND 2100),
  mes        smallint       NOT NULL CHECK (mes BETWEEN 1 AND 12),
  -- Reais por arroba (15 kg de carcaça), na mesma faixa que a leitura das fontes aceita
  preco      numeric(10, 2) NOT NULL CHECK (preco BETWEEN 50 AND 2000),
  fonte      text           NOT NULL CHECK (length(btrim(fonte)) BETWEEN 2 AND 200),
  -- Quando o preço do mês foi gravado ou mudou pela última vez (o job atualiza no ON CONFLICT)
  atualizado_em timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (uf, categoria, ano, mes)
);

-- Bahia, boi gordo, de janeiro de 2017 a dezembro de 2026: médias mensais estaduais publicadas pela Agrolink
INSERT INTO media_mensal_estado (uf, categoria, ano, mes, preco, fonte)
SELECT 'BA', 'boi_gordo', v.ano, v.mes, v.preco, 'Agrolink'
FROM (VALUES
  (2017,  1, 154.24), (2017,  2, 144.47), (2017,  3, 141.54), (2017,  4, 139.44), (2017,  5, 140.16), (2017,  6, 141.28),
  (2017,  7, 138.17), (2017,  8, 137.86), (2017,  9, 140.35), (2017, 10, 141.10), (2017, 11, 140.56), (2017, 12, 145.92),
  (2018,  1, 149.81), (2018,  2, 147.69), (2018,  3, 145.64), (2018,  4, 143.51), (2018,  5, 142.14), (2018,  6, 141.52),
  (2018,  7, 141.22), (2018,  8, 142.39), (2018,  9, 143.21), (2018, 10, 144.04), (2018, 11, 144.74), (2018, 12, 150.50),
  (2019,  1, 151.77), (2019,  2, 149.28), (2019,  3, 147.74), (2019,  4, 150.69), (2019,  5, 153.13), (2019,  6, 150.96),
  (2019,  7, 152.04), (2019,  8, 152.74), (2019,  9, 153.54), (2019, 10, 157.81), (2019, 11, 174.84), (2019, 12, 195.92),
  (2020,  1, 187.66), (2020,  2, 187.15), (2020,  3, 187.14), (2020,  4, 185.89), (2020,  5, 186.21), (2020,  6, 198.26),
  (2020,  7, 216.01), (2020,  8, 231.03), (2020,  9, 251.38), (2020, 10, 253.31), (2020, 11, 269.55), (2020, 12, 263.90),
  (2021,  1, 265.25), (2021,  2, 279.28), (2021,  3, 282.07), (2021,  4, 284.72), (2021,  5, 293.71), (2021,  6, 290.36),
  (2021,  7, 293.49), (2021,  8, 293.50), (2021,  9, 291.18), (2021, 10, 277.63), (2021, 11, 279.97), (2021, 12, 309.17),
  (2022,  1, 312.47), (2022,  2, 304.01), (2022,  3, 295.38), (2022,  4, 290.59), (2022,  5, 281.48), (2022,  6, 271.76),
  (2022,  7, 279.99), (2022,  8, 275.27), (2022,  9, 269.24), (2022, 10, 266.53), (2022, 11, 273.58), (2022, 12, 277.60),
  (2023,  1, 273.42), (2023,  2, 260.87), (2023,  3, 246.44), (2023,  4, 251.83), (2023,  5, 234.54), (2023,  6, 214.11),
  (2023,  7, 214.16), (2023,  8, 206.77), (2023,  9, 193.15), (2023, 10, 213.23), (2023, 11, 215.10), (2023, 12, 217.90),
  (2024,  1, 232.12), (2024,  2, 233.71), (2024,  3, 220.30), (2024,  4, 212.79), (2024,  5, 206.06), (2024,  6, 197.88),
  (2024,  7, 202.44), (2024,  8, 207.55), (2024,  9, 227.02), (2024, 10, 261.95), (2024, 11, 298.63), (2024, 12, 298.29),
  (2025,  1, 292.11), (2025,  2, 283.96), (2025,  3, 270.96), (2025,  4, 276.68), (2025,  5, 280.60), (2025,  6, 278.86),
  (2025,  7, 273.13), (2025,  8, 270.60), (2025,  9, 283.46), (2025, 10, 287.07), (2025, 11, 301.96), (2025, 12, 311.63),
  (2026,  1, 306.23), (2026,  2, 307.30), (2026,  3, 320.47), (2026,  4, 327.84), (2026,  5, 324.09), (2026,  6, 320.21),
  (2026,  7, 315.16), (2026,  8, 321.08), (2026,  9, 333.24), (2026, 10, 355.18), (2026, 11, 377.63), (2026, 12, 392.15)
) AS v (ano, mes, preco);
