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
- Front web (2026-12-13): o token de renovação vai também num cookie `HttpOnly; Secure; SameSite=None; Partitioned`
  com `Path=/api/v1/auth` (`CookieRenovacao`), gravado ao entrar, renovar e trocar a senha. `renovar` e `sair` usam o
  token do corpo e, sem ele, o do cookie; `sair` apaga o cookie; renovação recusada com o cookie também o apaga.
  `lembrar: false` no `entrar` grava um cookie de sessão (`rebrota_renovacao_sessao`, some ao fechar o navegador), como
  o "Lembrar de mim" do protótipo. O CORS libera credenciais só para `Cors:Origens`, e essas rotas só aceitam JSON (o
  navegador pede licença antes), o que barra pedido forjado de outro site.

## Consequências

- O app guarda o token de renovação no armazenamento seguro do aparelho; o front web não o guarda (fica no cookie) e
  renova ao abrir: recarregar a página não pede a senha.
- Com o front e a API em sites diferentes (dois endereços `*.onrender.com`), o cookie é de terceiros: o Safari (iPhone)
  os bloqueia, e lá recarregar ainda pede a senha. Com os dois no mesmo domínio (`app.` e `api.` do mesmo endereço
  próprio), o cookie é do mesmo site e vale em todos os navegadores.
- Trocar `Tokens__Chave` derruba só os tokens de acesso (o app renova sozinho).
- Falta: a limpeza das sessões vencidas (junto da `LimpezaDeAcessos`) e o "encerrar as sessões" do painel de suporte
  (o carimbo já faz o efeito).
