-- Reserva legal (Código Florestal, Lei 12.651/2012): parte do imóvel com vegetação nativa que precisa
-- ser mantida. Na caatinga ela costuma ficar na área de caatinga, mas não dá para presumir: o técnico
-- marca a área na área técnica, conforme o CAR da fazenda.
ALTER TABLE area ADD COLUMN reserva_legal boolean NOT NULL DEFAULT false;
