-- Cadastro do produtor pela tela de entrar e a fazenda pelo CAR.
-- 1. A conta nova: o produtor cria a dele (nome, celular ou e-mail e senha) e já entra. Fica na trilha de acessos
--    ("criou_conta"), com o IP, como as entradas.
-- 2. A fazenda pelo CAR: o desenho do imóvel no SICAR vira o contorno da fazenda e uma "Área aberta" (como um KML só
--    com o contorno). O número do CAR fica na fazenda e não entra duas vezes no Rebrota (o número é público: quem
--    digitar o CAR de outro esbarra no índice e fala com o suporte). A trava das vizinhas (0022) vale igual.
-- 3. A conferência: a fazenda que o próprio produtor criou pelo CAR (cadastro = 'produtor_car') já é usada na hora,
--    mas fica "a conferir" até o administrador conferir (conferida_em). Até lá o satélite não começa: a divisão de
--    pasto não se aprova sozinha e o KML do script não sai.
--
-- Para desfazer: ALTER TABLE fazenda DROP COLUMN car_codigo, DROP COLUMN cadastro, DROP COLUMN conferida_em,
--                DROP COLUMN conferida_por; voltar o CHECK de acesso.resultado (sem 'criou_conta', depois de apagar
--                essas linhas da trilha, que é imutável: desligar o gatilho antes).

ALTER TABLE fazenda
  ADD COLUMN car_codigo    text        CHECK (car_codigo ~ '^[A-Z]{2}-[0-9]{7}-[0-9A-F]{32}$'),
  ADD COLUMN cadastro      text        NOT NULL DEFAULT 'admin' CHECK (cadastro IN ('admin', 'produtor_car')),
  ADD COLUMN conferida_em  timestamptz,
  ADD COLUMN conferida_por uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  ADD CONSTRAINT ck_fazenda_conferida CHECK ((conferida_em IS NULL) = (conferida_por IS NULL)),
  ADD CONSTRAINT ck_fazenda_conferida_car CHECK (conferida_em IS NULL OR cadastro = 'produtor_car'),
  -- A do produtor nasce do desenho do CAR: sempre com o número
  ADD CONSTRAINT ck_fazenda_produtor_car CHECK (cadastro = 'admin' OR car_codigo IS NOT NULL);
CREATE UNIQUE INDEX ux_fazenda_car ON fazenda (car_codigo) WHERE car_codigo IS NOT NULL;
CREATE INDEX ix_fazenda_a_conferir ON fazenda (criado_em) WHERE cadastro = 'produtor_car' AND conferida_em IS NULL;

ALTER TABLE acesso DROP CONSTRAINT acesso_resultado_check;
ALTER TABLE acesso ADD CONSTRAINT acesso_resultado_check CHECK (resultado IN
  ('entrou', 'saiu', 'senha_incorreta', 'login_desconhecido', 'usuario_desativado', 'bloqueou', 'tentou_bloqueado', 'criou_conta'));
