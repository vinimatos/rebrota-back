-- Uma escala só para a altura do capim. O "Medir o capim" do pasto (medida_capim, 0018) tinha três alturas (canela,
-- joelho, cintura) e a medida da lotação (area_forragem, 0104) tinha cinco (rente ao chão, tornozelo, canela, joelho,
-- cintura), com a cobertura do chão e o estado. Na seca do sertão o capim muitas vezes não passa do tornozelo, e as duas
-- telas perguntavam a mesma coisa de jeitos diferentes. Agora as duas fazem as mesmas três perguntas, e a medida do
-- pasto grava nas duas tabelas (o lembrete de 15 dias e a conta da lotação). Só adições: nada é apagado ou regravado;
-- as medidas antigas continuam valendo, só com a altura (cobertura e estado vazios).
--
-- Para desfazer (só sem medidas novas rente ao chão ou no tornozelo):
--   ALTER TABLE medida_capim DROP CONSTRAINT ck_medida_capim_cobertura_estado, DROP COLUMN cobertura, DROP COLUMN estado,
--     DROP CONSTRAINT medida_capim_altura_check,
--     ADD CONSTRAINT medida_capim_altura_check CHECK (altura IN ('canela', 'joelho', 'cintura'));

ALTER TABLE medida_capim
  DROP CONSTRAINT medida_capim_altura_check,
  ADD CONSTRAINT medida_capim_altura_check CHECK (altura IN ('rente_ao_chao', 'tornozelo', 'canela', 'joelho', 'cintura')),
  ADD COLUMN cobertura text CHECK (cobertura IN ('pouca', 'metade', 'quase_toda')),
  ADD COLUMN estado    text CHECK (estado IN ('verde', 'meio_seco', 'seco')),
  -- As duas vêm juntas (medida nova) ou nenhuma (medida de antes da escala única)
  ADD CONSTRAINT ck_medida_capim_cobertura_estado CHECK ((cobertura IS NULL) = (estado IS NULL));
