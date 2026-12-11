-- Consulta por CAR: certificação do INCRA só pelo SIGEF.
--
-- O acervo fundiário do INCRA (acervofundiario.incra.gov.br), de onde vinham as parcelas certificadas do SIGEF e do SNCI,
-- saiu do ar (o endereço não existe mais). O SIGEF passou para o GeoPortal do INCRA (geoportal.incra.gov.br); o SNCI, a
-- certificação de antes de 2013, não tem outra consulta pública. A consulta passa a guardar se o SNCI foi consultado,
-- para o relatório não dizer "não possui" de uma certificação que não foi olhada.
--
-- certificacao_snci: true = SIGEF e SNCI consultados; false = só o SIGEF; nula = consulta de antes desta migration
-- (quando o acervo respondia, o SNCI era consultado) ou sem a certificação. Só existe quando a certificação foi consultada.
--
-- Para desfazer: ALTER TABLE consulta_car DROP COLUMN certificacao_snci.

ALTER TABLE consulta_car
  ADD COLUMN certificacao_snci boolean
    CONSTRAINT consulta_car_certificacao_snci_com_situacao CHECK (certificacao_snci IS NULL OR situacao_certificacao IS NOT NULL);
