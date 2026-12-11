-- Colchete entra como tipo de estrutura da manutenção: a porteira simples de arame farpado e varas, que se abre
-- soltando a laçada, muito comum nas fazendas do sertão.
--
-- Para desfazer: trocar os colchetes por 'porteira' e voltar o CHECK de tipo (sem 'colchete').

ALTER TABLE estrutura DROP CONSTRAINT estrutura_tipo_check;
ALTER TABLE estrutura ADD CONSTRAINT estrutura_tipo_check
  CHECK (tipo IN ('cerca', 'porteira', 'colchete', 'bebedouro', 'bomba', 'poco', 'cocho', 'cisterna', 'caixa_dagua', 'agua_encanada', 'outro'));
