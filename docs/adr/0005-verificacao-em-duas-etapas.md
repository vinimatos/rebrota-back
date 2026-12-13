# Verificação em duas etapas por e-mail

- **Status:** Padrão provisório (prazos e limites a confirmar; seguem o eHub Fiscal)
- **Data:** 2026-12-13

## Contexto

Só a senha protege a conta, e o produtor usa a mesma senha em vários lugares. O responsável pediu a verificação em
duas etapas, os e-mails de cadastro e de senha errada, e que o código não seja pedido de novo por 10 dias no mesmo
navegador, para a mesma pessoa. A referência é o eHub Fiscal (código de 6 números por e-mail, Brevo, aparelho
confiável). Parte das contas entra pelo celular e não tem e-mail.

## Decisão

- **E-mail da conta** (`usuario.email`, migration 0097): opcional. Quem entra pelo e-mail já tem (o login vira o
  e-mail, ainda sem confirmar); quem entra pelo celular informa em Minha conta (`PUT api/v1/conta/email`, com a senha
  atual; o e-mail antigo recebe um aviso). Sem e-mail, a conta entra só com a senha.
- **Código:** depois da senha certa e do acesso aprovado, quem tem e-mail recebe um código de 6 números (vale 5
  minutos, 5 tentativas, uma vez só; o novo anula os anteriores). No banco, só o HMAC-SHA256 com a chave da API
  (`codigo_verificacao`). Outro código só 60 segundos depois do último que ainda vale, e no máximo 5 a cada 15
  minutos. O e-mail que não sai apaga o código.
- **Etapa:** `POST auth/entrar` devolve `sessao` ou `verificacao` (o token da etapa, assinado com a chave da API, com o
  id, o carimbo e a validade de 10 minutos; o e-mail mascarado). A entrada termina em `POST auth/verificar`; `POST
  auth/reenviar` manda outro código. As duas ficam sem login (lista do teste de arquitetura).
- **Bloqueio:** o código errado conta nas mesmas falhas da senha (5 seguidas param o acesso por 15 minutos) e a senha
  certa não as zera enquanto falta o código (senão daria para tentar códigos sem fim). Ao bloquear, a pessoa recebe um
  e-mail.
- **E-mail ainda não confirmado:** a etapa traz `podeSeguirSemCodigo` e a pessoa pode entrar sem o código (o e-mail
  pode estar errado). O primeiro código certo confirma o e-mail; daí em diante, só com o código.
- **Aparelho lembrado:** "Não pedir o código neste aparelho por 10 dias" grava um token aleatório num cookie HttpOnly
  (`rebrota_aparelho`, as mesmas regras do cookie de renovação) e, para o app, na resposta (`tokenAparelho`, mandado
  de volta no `entrar`). No banco, o SHA-256 do token, o carimbo do usuário e um hash do navegador sem os números de
  versão (`aparelho_confiavel`). Vale só para a mesma pessoa, no mesmo navegador, com o mesmo carimbo: trocar a senha
  ou "encerrar as sessões" derruba todos. O suporte sempre recebe o código.
- **E-mails** pela API HTTP da Brevo, sem o pacote dela (`EmailBrevo`, 10 segundos de limite): código, pedido de acesso
  recebido, acesso aprovado, bloqueio e troca do e-mail. As frases ficam em `emails` e `verificacao` no
  `frases.pt-BR.json`.
- **Liga e desliga:** com `Email__BrevoChave`, a verificação liga; `Seguranca__DoisFatores=false` desliga. Sem a chave,
  nada sai (só o log) e a verificação fica desligada: ninguém fica preso esperando um código que não chega.
- O histórico de acessos não ganhou resultados novos (o monólito lê a mesma tabela): o código errado entra como
  `senha_incorreta`, e o bloqueio como `bloqueou`.

## Consequências

- A resposta de `auth/entrar` mudou de `SessaoDto` para `EntradaDto` (`sessao`, `verificacao`, `tokenAparelho`,
  `aparelhoExpiraEm`): o front e o app tratam as duas etapas.
- Se a Brevo cair, quem tem o e-mail confirmado só entra num aparelho lembrado (a mensagem diz para tentar de novo).
  Para sair do aperto: `Seguranca__DoisFatores=false` até a Brevo voltar.
- O domínio do remetente (`Email__Remetente`, padrão `nao-responda@rebrota.app`) precisa estar autenticado na Brevo
  (SPF e DKIM no DNS).
