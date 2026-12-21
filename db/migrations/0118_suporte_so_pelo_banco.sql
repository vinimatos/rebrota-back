-- A marca de suporte ("super root": vê e grava tudo) só muda por quem está no banco, de propósito. Nenhuma rota da
-- API grava usuario.suporte; esta trava garante que um erro de código futuro (ou um pedido forjado que chegue a um
-- UPDATE) também não consiga ligá-la. Criar um usuário já marcado também é recusado.
--
-- Para ligar ou desligar (no console do banco, uma transação só):
--   BEGIN;
--   SET LOCAL rebrota.mudar_suporte = 'sim';
--   UPDATE usuario SET suporte = true WHERE lower(login) = 'voce@exemplo.com';
--   COMMIT;
-- O SET LOCAL vale só até o COMMIT. Ligar ou desligar troca o carimbo (0002) e derruba as sessões abertas.
CREATE FUNCTION usuario_suporte_so_pelo_banco() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF (TG_OP = 'INSERT' AND NEW.suporte) OR (TG_OP = 'UPDATE' AND NEW.suporte IS DISTINCT FROM OLD.suporte) THEN
    IF coalesce(current_setting('rebrota.mudar_suporte', true), '') <> 'sim' THEN
      RAISE EXCEPTION 'A marca de suporte só muda direto no banco (procedimento da migração 0118).'
        USING ERRCODE = 'insufficient_privilege';
    END IF;
  END IF;
  RETURN NEW;
END $$;

CREATE TRIGGER tg_usuario_suporte_so_pelo_banco BEFORE INSERT OR UPDATE OF suporte ON usuario
  FOR EACH ROW EXECUTE FUNCTION usuario_suporte_so_pelo_banco();
