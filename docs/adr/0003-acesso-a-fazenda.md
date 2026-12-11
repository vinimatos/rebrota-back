# Acesso à fazenda num lugar só

- **Status:** Aceita (as regras são as do protótipo)
- **Data:** 2026-12-11

## Contexto

No protótipo as regras de quem vê e grava numa fazenda estavam espalhadas em `UsuarioAtual` (`VeFazenda`/`GravaNa`),
`AcessoGado`, `FiltroEquipe` (telas de dinheiro por nome de página), `FiltroSoLeitura` (telas de formulário e a
trilha) e na tela da equipe. Numa API, uma rota sem a conferência expõe a fazenda de outro.

## Decisão

- As regras ficam no Core, puras e testadas: `RegrasDeAcesso.Na(fazenda, quem)` e `RegrasDeAcesso.Decidir(...)`.
- A API aplica com `[AcessoFazenda(Uso, DadosDoProdutor, Dinheiro, Trilha)]`, antes do handler: 404 para fazenda de
  outro (e para o vaqueiro no dinheiro, e para o administrador comum nos dados do produtor), 403 "só leitura" para o
  administrador comum gravar, trilha do suporte quando ele grava em nome do dono e dá certo.
- O handler lê a fazenda do `ContextoDaFazenda` e nunca compara o dono por conta própria.
- Um teste de arquitetura recusa rota com `{fazendaId}` sem o atributo e gravação sem `Trilha`.
- O banco não deixa administrador nem suporte entrar na equipe (gatilho da 0042): para eles, valem só as regras de
  administrador e de suporte.

## Consequências

Rota que recebe um item da fazenda (área, lote, animal) confere no handler que o item é desta fazenda (404 se não).
