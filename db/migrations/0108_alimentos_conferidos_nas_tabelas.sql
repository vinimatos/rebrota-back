-- Catálogo dos alimentos conferido com as tabelas publicadas (a área técnica pediu para tirar o "a validar").
--
-- A composição deixa de ser o meio das faixas do documento "Gado Confinado no Semiárido Nordestino" e passa a ser a das
-- tabelas publicadas. Base principal: Tabelas brasileiras de composição de alimentos para bovinos (Valadares Filho et
-- al., 2006, UFV), reproduzidas pela Embrapa:
--   * Pereira, Araújo, Voltolini e Barreiros (Embrapa Semiárido), "Manejo nutricional de ovinos e caprinos em regiões
--     semi-áridas", 2007, Tabela 4: palma, feno de capim-buffel, milho, sorgo e farelo de soja.
--     https://www.alice.cnptia.embrapa.br/alice/bitstream/doc/157878/1/OPB1718.pdf
--   * Gonçalves, Borges e Ferreira (ed.), "Alimentos para gado de leite", FEPMVZ, 2009 (repositório da Embrapa): silagem
--     de sorgo (cap. 1, Tabela 2), gordura do milho e do sorgo (Tabela 1 do milheto), do farelo de soja e o caroço de
--     algodão (Tabela 1 do caroço).
--     https://www.alice.cnptia.embrapa.br/alice/bitstream/doc/916719/1/LivroeCapaAlimentosparaGadodeLeite.pdf
-- Gordura (EE) que a tabela brasileira não traz nesses documentos:
--   * palma: Tosto et al. (Embrapa Semiárido), Rev. Bras. Saúde Prod. An., 2007 (0,98% da MS).
--     https://www.alice.cnptia.embrapa.br/alice/bitstream/doc/1149212/1/Composicao-quimica-e-estimativa-de-energia-2007.pdf
--   * silagem de sorgo: Antoniassi et al., Embrapa Agroindústria de Alimentos, BPD 35, 2020, Tabela 1 (1,1% da MS).
--     https://www.infoteca.cnptia.embrapa.br/infoteca/bitstream/doc/1126940/1/BPD-35-composic807ao-palma-pronto.pdf
--   * feno de capim-buffel: Embrapa Semiárido, Documentos 259, 2014, Tabela 1 (capim-buffel na seca, 1,4% da MS).
--     https://www.infoteca.cnptia.embrapa.br/infoteca/bitstream/doc/1004196/1/SDC259.pdf
-- Ureia: Embrapa Rondônia, Documentos 167, 2020, Tabela 2 (MS 99%, equivalente proteico 281%).
--   https://www.infoteca.cnptia.embrapa.br/infoteca/bitstream/doc/1123902/1/cpafro-18428-doc167.pdf
--
-- Fica "a validar" só o feno de capim-buffel: nenhuma tabela publicada consultada traz o NDT do feno (a Tabela 4 da
-- Embrapa Semiárido deixa o campo vazio). O NDT continua o do documento (48 a 55%) até o zootecnista conferir.
-- O núcleo ou sal mineral não tem composição de tabela: vale a garantia no rótulo do fabricante, e por isso sai do
-- "a validar" (não há o que conferir aqui).
--
-- Só muda o que ninguém corrigiu pela área técnica (atualizado_em nulo). Como antes, a correção não mexe nos alimentos
-- que as fazendas já copiaram: cada fazenda corrige a sua pelo laudo.
--
-- Para desfazer: voltar os valores de 0064 (e a fonte da palma de 0090) com a_validar = true.

UPDATE ingrediente_catalogo AS c
SET ms_pct = v.ms, pb_pct = v.pb, ndt_pct = v.ndt, fdn_pct = v.fdn, ee_pct = v.ee, fonte = v.fonte, a_validar = v.a_validar
FROM (VALUES
  ('palma', 10.20, 4.95, 65.04, 32.06, 0.98,
   'Tabela brasileira (Valadares Filho et al., 2006) na Embrapa Semiárido (Pereira et al., 2007, Tabela 4); EE: Embrapa Semiárido (Tosto et al., 2007)',
   false),
  ('silagem_sorgo', 30.82, 6.69, 57.23, 61.41, 1.10,
   'Tabela brasileira (Valadares Filho et al., 2006) em "Alimentos para gado de leite" (2009, Tabela 2); EE: Embrapa Agroindústria de Alimentos, BPD 35 (2020)',
   false),
  ('feno_buffel', 93.28, 4.92, 51.50, 77.30, 1.40,
   'Tabela brasileira (Valadares Filho et al., 2006) na Embrapa Semiárido (Pereira et al., 2007, Tabela 4); EE: Embrapa Semiárido, Documentos 259; NDT: documento (48 a 55%), sem valor publicado para o feno',
   true),
  ('milho_moido', 87.64, 9.11, 87.24, 13.98, 4.07,
   'Tabela brasileira (Valadares Filho et al., 2006) na Embrapa Semiárido (Pereira et al., 2007, Tabela 4) e em "Alimentos para gado de leite" (2009)',
   false),
  ('sorgo_grao', 87.90, 9.54, 80.35, 14.21, 3.03,
   'Tabela brasileira (Valadares Filho et al., 2006) na Embrapa Semiárido (Pereira et al., 2007, Tabela 4) e em "Alimentos para gado de leite" (2009)',
   false),
  ('farelo_soja', 88.61, 48.78, 81.54, 14.62, 1.71,
   'Tabela brasileira (Valadares Filho et al., 2006) na Embrapa Semiárido (Pereira et al., 2007, Tabela 4) e em "Alimentos para gado de leite" (2009)',
   false),
  ('caroco_algodao', 90.64, 22.62, 81.92, 46.04, 18.90,
   'Tabela brasileira (Valadares Filho et al., 2006) em "Alimentos para gado de leite" (2009, cap. do caroço de algodão, Tabela 1)',
   false),
  ('ureia', 99.00, 281.00, 0, 0, 0,
   'Embrapa Rondônia, Documentos 167 (2020, Tabela 2): MS 99%, equivalente proteico 281%; sem energia nem fibra',
   false),
  ('mineral', 98.00, 0, 0, 0, 0,
   'Sem proteína nem energia: os minerais vêm da garantia no rótulo do fabricante (vale o rótulo do saco)',
   false)
) AS v (codigo, ms, pb, ndt, fdn, ee, fonte, a_validar)
WHERE c.codigo = v.codigo AND c.atualizado_em IS NULL;
