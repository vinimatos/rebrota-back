# Sessão por token com renovação e rotação

- **Status:** Padrão provisório (prazos de 30 minutos e 60 dias a confirmar)
- **Data:** 2026-12-11

## Contexto

O protótipo usava cookie com "lembrar de mim" (60 dias) e conferia, a cada pedido, o carimbo do usuário (trocar a
senha ou desativar o acesso derrubava a sessão). O app nativo e o front em outro domínio pedem token. O produtor não
pode digitar a senha toda semana, e o celular pode ser perdido.

## Decisão

- Token de acesso JWT (HMAC-SHA256, 30 minutos) no `Authorization: Bearer`, com o id, o carimbo e os papéis.
- Token de renovação aleatório (32 bytes, 60 dias desde a última renovação), gravado só como SHA-256 em `sessao_api`
  (migration 0096). Cada uso troca o token (rotação); o reuso de um token já usado encerra a entrada inteira (a
  "família") e vai para o log.
- Cada pedido confere no banco se o usuário segue ativo e aprovado e se o carimbo é o do token (a mesma conferência
  do cookie). Trocar a senha devolve uma sessão nova para o aparelho que trocou; os outros saem.
- Senha temporária: só as rotas da conta respondem até trocar.

## Consequências

- O app guarda o token de renovação no armazenamento seguro do aparelho; o front web, em memória + renovação ao abrir.
- Trocar `Tokens__Chave` derruba só os tokens de acesso (o app renova sozinho).
- Falta: a limpeza das sessões vencidas (junto da `LimpezaDeAcessos`) e o "encerrar as sessões" do painel de suporte
  (o carimbo já faz o efeito).
