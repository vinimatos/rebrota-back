-- Protocolos da área técnica e acesso por convite.
--
-- 1. Acesso por convite (usuario.acesso): a conta que o próprio produtor cria em "Criar meu acesso" nasce
--    'em_analise' e não entra até a área técnica aprovar; 'recusado' também não entra. Quem a área técnica ou o dono
--    da fazenda (equipe) cria já nasce 'aprovado', como todos os usuários de antes. A decisão grava quando e quem.
-- 2. O que a pessoa cria (usuario.cria): gado de corte, gado de leite, ovelhas, cabras. Respondido no cadastro; os
--    modelos de protocolo que a fazenda vê são os do que o dono cria (sem resposta, todos).
-- 3. Catálogo de protocolos (protocolo_modelo e protocolo_modelo_semana): o que antes era fixo no código
--    (ServicoProtocolo.Modelos), agora mantido pela área técnica, com a fonte (publicação e link), como dar, os
--    cuidados e, quando a fonte é de outra região, o aviso. Com semanas, a fazenda copia ("Usar este modelo") e a
--    cópia é dela (corrigir o catálogo não mexe nas cópias); sem semanas é uma orientação (só leitura). Só o que está
--    publicado aparece para o produtor; a_validar e nota são só da área técnica.
-- 4. Catálogo de alimentos: a palma ganha a fonte da Embrapa Meio-Norte para a fibra.
--
-- Para desfazer: DROP TABLE protocolo_modelo_semana, protocolo_modelo; ALTER TABLE usuario DROP COLUMN acesso,
--                acesso_decidido_em, acesso_decidido_por, cria; voltar acesso_resultado_check (0074) e a fonte da palma.

-- 1 e 2. Usuário ------------------------------------------------------------------------------------------------------

ALTER TABLE usuario
  ADD COLUMN acesso              text        NOT NULL DEFAULT 'aprovado' CHECK (acesso IN ('em_analise', 'aprovado', 'recusado')),
  ADD COLUMN acesso_decidido_em  timestamptz,
  ADD COLUMN acesso_decidido_por uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  ADD COLUMN cria                text[]      NOT NULL DEFAULT '{}'
    CHECK (cria <@ ARRAY['corte', 'leite', 'ovinos', 'caprinos']::text[]),
  ADD CONSTRAINT ck_usuario_acesso_decidido CHECK ((acesso_decidido_em IS NULL) = (acesso_decidido_por IS NULL)),
  -- Em análise ainda não tem decisão; recusado sempre tem
  ADD CONSTRAINT ck_usuario_em_analise CHECK (acesso <> 'em_analise' OR acesso_decidido_em IS NULL),
  ADD CONSTRAINT ck_usuario_recusado CHECK (acesso <> 'recusado' OR acesso_decidido_em IS NOT NULL);
CREATE INDEX ix_usuario_em_analise ON usuario (criado_em) WHERE acesso = 'em_analise';

-- A senha certa de quem ainda espera a aprovação (ou foi recusado) também fica na trilha de acessos
ALTER TABLE acesso DROP CONSTRAINT acesso_resultado_check;
ALTER TABLE acesso ADD CONSTRAINT acesso_resultado_check CHECK (resultado IN
  ('entrou', 'saiu', 'senha_incorreta', 'login_desconhecido', 'usuario_desativado', 'bloqueou', 'tentou_bloqueado', 'criou_conta',
   'acesso_em_analise', 'acesso_recusado'));

-- 3. Catálogo de protocolos ------------------------------------------------------------------------------------------

CREATE TABLE protocolo_modelo (
  id              bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  nome            text        NOT NULL CHECK (length(btrim(nome)) BETWEEN 2 AND 60),
  fase            text        NOT NULL CHECK (fase IN ('recria', 'engorda', 'outra')),
  -- Para quem cria o quê (pelo menos um)
  para            text[]      NOT NULL CHECK (cardinality(para) > 0 AND para <@ ARRAY['corte', 'leite', 'ovinos', 'caprinos']::text[]),
  -- Para o produtor: como dar, os cuidados e, se a fonte é de outra região, o aviso
  como_dar        text        NOT NULL CHECK (length(btrim(como_dar)) BETWEEN 3 AND 600),
  cuidados        text        CHECK (cuidados IS NULL OR length(btrim(cuidados)) BETWEEN 3 AND 900),
  aviso_regiao    text        CHECK (aviso_regiao IS NULL OR length(btrim(aviso_regiao)) BETWEEN 3 AND 300),
  -- A publicação exata (autor, instituição, ano) e o endereço dela
  fonte           text        NOT NULL CHECK (length(btrim(fonte)) BETWEEN 3 AND 400),
  fonte_link      text        CHECK (fonte_link IS NULL OR fonte_link ~ '^https://[^\s]+$'),
  -- Só da área técnica
  a_validar       boolean     NOT NULL DEFAULT true,
  nota            text        CHECK (nota IS NULL OR length(btrim(nota)) BETWEEN 1 AND 600),
  publicado       boolean     NOT NULL DEFAULT false,
  ordem           integer     NOT NULL DEFAULT 100,
  criado_em       timestamptz NOT NULL DEFAULT now(),
  criado_por      uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  atualizado_em   timestamptz,
  atualizado_por  uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  CHECK ((atualizado_em IS NULL) = (atualizado_por IS NULL))
);
CREATE UNIQUE INDEX ux_protocolo_modelo_nome ON protocolo_modelo (lower(btrim(nome)));

-- As mesmas regras das semanas do protocolo da fazenda (0021), para a cópia sempre caber
CREATE TABLE protocolo_modelo_semana (
  modelo_id  bigint        NOT NULL REFERENCES protocolo_modelo (id) ON DELETE CASCADE,
  semana     integer       NOT NULL CHECK (semana BETWEEN 1 AND 12),
  pct_min    numeric(4, 2) NOT NULL CHECK (pct_min > 0 AND pct_min <= 5),
  pct_max    numeric(4, 2) NOT NULL CHECK (pct_max >= pct_min AND pct_max <= 5),
  PRIMARY KEY (modelo_id, semana)
);

-- Os modelos de antes e as orientações conferidas nas publicações (dezembro de 2026)
INSERT INTO protocolo_modelo (nome, fase, para, como_dar, cuidados, aviso_regiao, fonte, fonte_link, a_validar, nota, publicado, ordem) VALUES
('Sal proteinado na seca', 'outra', ARRAY['corte', 'leite', 'ovinos', 'caprinos'],
 'À vontade no cocho, no pasto. Nas duas primeiras semanas, misture meio a meio com sal comum para os animais se acostumarem. Cada animal come em média 0,1% do peso por dia: cerca de 300 g o boi e 40 g a ovelha ou a cabra.',
 'Precisa de pasto seco à disposição. Cocho com furos e protegido da chuva: com ureia, a água parada no cocho pode intoxicar. Para ovelhas e cabras, use sal mineral próprio para elas (o de boi pode intoxicar). Fórmula para 100 kg: 27 kg de milho ou sorgo moído, 15 kg de farelo de soja ou de algodão, 10 kg de ureia, 18 kg de sal mineral e 30 kg de sal comum.',
 NULL,
 'Embrapa Semiárido. Sal proteinado (folder). Petrolina-PE, 2011.',
 'https://www.infoteca.cnptia.embrapa.br/infoteca/bitstream/doc/159125/1/ID35740.pdf',
 false, NULL, true, 10),
('Proteico-energético na recria', 'recria', ARRAY['corte'],
 'No cocho, uma vez por dia. Comece com pouco e suba toda semana, até 0,3% a 0,5% do peso de cada animal por dia.',
 'O concentrado faz o animal comer menos pasto, e isso aumenta quanto mais concentrado se dá. O ganho da seca se perde se nas águas não houver um plano para o lote. Faça a conta com o preço do concentrado antes de aumentar.',
 NULL,
 'Brito, R. M. de e outros. Potencial simbiótico e bio-econômico da suplementação alimentar de bovinos jovens em pastagens cultivadas de Brachiaria brizantha cv. Marandu. Embrapa Pecuária Sudeste, São Carlos-SP, 2002.',
 'https://www.alice.cnptia.embrapa.br/alice/bitstream/doc/46122/1/PROCIGMC2002.00013.PDF',
 false, 'A subida semana a semana é a usada na região. A publicação trata de até 1% do peso para ganhar mais de 0,5 kg por dia; este modelo fica abaixo disso.', true, 20),
('Ração de semiconfinamento na engorda', 'engorda', ARRAY['corte'],
 'No cocho, com o lote no pasto. Comece com pouco e suba toda semana, como na tabela. Com cerca de 1% do peso de cada animal por dia, o ganho esperado é de 700 g a 1 kg por dia.',
 'É a suplementação de maior risco: o gasto é alto e o ganho depende de ter pasto. Use pasto vedado com bastante capim e deixe 50 a 60 cm de cocho por animal, para todos comerem ao mesmo tempo. Para mais de 60 dias, tenha dois ou mais pastos vedados para usar em sequência.',
 'Pensado para o cerrado com lavoura (Embrapa Meio-Norte); no sertão, confira com o seu técnico.',
 'Embrapa. Suplementação de bovinos de corte na integração lavoura-pecuária-floresta (capítulo 34).',
 'https://www.infoteca.cnptia.embrapa.br/infoteca/bitstream/doc/938944/1/Suplementacaodebovinosdecortenaintegracao.pdf',
 true, 'A publicação fala em cerca de 1% do peso (na matéria seca). A semana 4 deste modelo vai de 1,0% a 1,5%: conferir se o teto fica em 1,0%.', true, 30),
('Sistema Santa Luzia', 'engorda', ARRAY['corte'],
 'Engorda de bovinos no pasto depois da colheita de grão (milho com braquiária), com mistura múltipla no cocho; com semiconfinamento ou confinamento na entressafra.',
 'Depende do pasto que fica depois da lavoura de grão, que a maior parte do sertão não tem.',
 'Pensado para o cerrado com lavoura do Maranhão (Embrapa Meio-Norte); no sertão, confira com o seu técnico.',
 'Teixeira Neto, M. L.; Araújo Neto, R. B. de; Frota, M. N. L. da. Considerações técnicas sobre terminação e engorda de bovinos em pastagem, semiconfinamento e confinamento em sistema ILPF nos cerrados do Maranhão: "Sistema Santa Luzia". Embrapa Meio-Norte, Teresina-PI, 2023.',
 'https://www.infoteca.cnptia.embrapa.br/infoteca/handle/doc/1155984',
 true, 'Os números das unidades demonstrativas (952,5 g por dia e 8,6 arrobas por hectare ao ano) não foram conferidos no texto completo.', true, 40),
('Mistura múltipla para ovelhas e cabras', 'outra', ARRAY['ovinos', 'caprinos'],
 'À vontade no cocho: o sal da mistura segura o consumo perto de 0,4% do peso por dia, cerca de 180 g para um animal adulto de 45 kg.',
 'Só para animais saudáveis e com pasto seco, palhada ou feno à disposição; não dê a animais famintos ou fracos. Use sal mineral próprio para ovinos e caprinos (o de bovinos pode intoxicar). Ureia demais mata: siga a fórmula, triture e misture bem, e use cocho com furos para a chuva escorrer. Fórmula para 100 kg (sal mineral sem sal comum, com sulfato de amônio): 36,7 kg de milho, sorgo ou raspa de mandioca triturados; 10 kg de farelo de soja, de algodão ou de mamona destoxificado; 3 kg de ureia; 0,3 kg de sulfato de amônio; 30 kg de sal comum e 20 kg de sal mineral.',
 NULL,
 'Galvani, D. B.; Bomfim, M. A. D. Mistura múltipla para caprinos e ovinos (folder). Embrapa Caprinos e Ovinos, 2015.',
 'https://www.infoteca.cnptia.embrapa.br/infoteca/bitstream/doc/1033437/1/2015CNPCFDMistura.pdf',
 false, NULL, true, 50),
('Ração dos cordeiros no cercado (creep feeding)', 'outra', ARRAY['ovinos', 'caprinos'],
 'Um cercado com entrada só para os cordeiros, com o cocho dentro, a partir da segunda semana de vida: começam com cerca de 30 g por dia e chegam a 100 a 150 g por dia até a desmama. Ração com cerca de 18% de proteína (milho e farelo de soja são os mais usados) e 5 a 8 cm de cocho por cordeiro.',
 'Completa o leite da ovelha, não substitui. Faça a conta do preço da ração contra o preço do cordeiro: o retorno costuma aparecer na terminação. Para cabritos há menos estudo do que para cordeiros.',
 NULL,
 'Embrapa Caprinos e Ovinos. Estratégias de alimentação para pequenos ruminantes no semiárido (folder). Catto, J. B. e outros. Terminação de cordeiros, com e sem suplementação na fase de cria. Embrapa, 2019.',
 'https://www.infoteca.cnptia.embrapa.br/infoteca/bitstream/doc/928471/1/FolderEstrategias.pdf',
 false, 'Segunda publicação: https://www.alice.cnptia.embrapa.br/handle/doc/1108790', true, 60),
('Palma forrageira', 'outra', ARRAY['corte', 'leite', 'ovinos', 'caprinos'],
 'Rica em energia, água e minerais, mas pobre em proteína e em fibra: dê sempre junto com volumoso de fibra (feno, silagem ou capim seco) e uma fonte de proteína.',
 'Sozinha ou em muita quantidade, a falta de fibra causa diarreia e outros problemas de digestão.',
 NULL,
 'Embrapa Meio-Norte. Palma forrageira na alimentação animal (Documentos 233). Santos e outros. Palma forrageira: redução de custos (Revista UFPB).',
 'https://www.infoteca.cnptia.embrapa.br/infoteca/bitstream/doc/1037123/1/PalmaForrageiraAlimentacaoAnimalDoc233.pdf',
 false, 'Segunda publicação: https://periodicos.ufpb.br/index.php/rcpa/article/download/72266/40500/221776', true, 70),
('Melancia forrageira', 'outra', ARRAY['corte', 'leite', 'ovinos', 'caprinos'],
 'Fruto plantado no semiárido para a seca, com mais de 12% de proteína e boa digestão, que pode ser guardado no campo.',
 'Ainda não há prazo certo de armazenamento: a composição do fruto muda com o tempo guardado.',
 NULL,
 'Embrapa Semiárido e Univasf. Características qualitativas de frutos de melancia forrageira colhidos em diferentes idades. Petrolina-PE.',
 'https://www.alice.cnptia.embrapa.br/alice/bitstream/doc/1086830/1/Caracteristicasqualitativas....pdf',
 false, NULL, true, 80),
('Silagem e feno para a seca', 'outra', ARRAY['corte', 'leite', 'ovinos', 'caprinos'],
 'Guarde a comida das águas para a seca: silagem (de sorgo ou de milho) e feno (de capim buffel ou de outros capins).',
 NULL,
 NULL,
 'Pereira, L. G. R. e outros. Conservação de alimentos (capítulo 8). Embrapa Semiárido.',
 'https://www.alice.cnptia.embrapa.br/alice/bitstream/doc/916945/1/08Conservacaodealimentos.pdf18122011.pdf',
 false, NULL, true, 90);

INSERT INTO protocolo_modelo_semana (modelo_id, semana, pct_min, pct_max)
SELECT m.id, s.semana, s.pct_min, s.pct_max
FROM protocolo_modelo m
JOIN (VALUES
  ('Sal proteinado na seca', 1, 0.1, 0.1),
  ('Proteico-energético na recria', 1, 0.1, 0.1),
  ('Proteico-energético na recria', 2, 0.2, 0.2),
  ('Proteico-energético na recria', 3, 0.3, 0.3),
  ('Proteico-energético na recria', 4, 0.3, 0.5),
  ('Ração de semiconfinamento na engorda', 1, 0.3, 0.3),
  ('Ração de semiconfinamento na engorda', 2, 0.6, 0.6),
  ('Ração de semiconfinamento na engorda', 3, 0.9, 0.9),
  ('Ração de semiconfinamento na engorda', 4, 1.0, 1.5),
  ('Mistura múltipla para ovelhas e cabras', 1, 0.4, 0.4)
) AS s (nome, semana, pct_min, pct_max) ON s.nome = m.nome;

-- 4. Catálogo de alimentos: a fonte da palma (a composição já estava dentro das faixas da Embrapa Meio-Norte) --------

UPDATE ingrediente_catalogo
SET fonte = 'Documento (MS 10 a 12%, PB 4 a 6%, NDT 62 a 68%); Embrapa Meio-Norte, Documentos 233 (MS 6,1 a 17,1%, PB 2,9 a 6,0%, FDN 20,1 a 32,8%); EE: literatura (aprox.)'
WHERE codigo = 'palma';
