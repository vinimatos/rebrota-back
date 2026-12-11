# Estrutura da API sobre o Core do protótipo

- **Status:** Aceita (responsável: "usar o ClinicCloud-api como referência")
- **Data:** 2026-12-11

## Contexto

O protótipo (Razor Pages) cresceu até 217 telas e vai virar um front (web, tablet e celular) e um app Android/iOS. O
`Rebrota.Core` já não dependia de tela: 1.500 testes, regras puras e repositórios Dapper. O responsável pediu o
ClinicCloud-api como referência.

## Decisão

- Um repositório só de back-end (`rebrota-back`), com o `Rebrota.Core` trazido inteiro (namespaces `PastoSatelite.*`
  → `Rebrota.*`) e uma `Rebrota.Api` com as pastas e o fluxo do ClinicCloud: `Controllers/v1` → `Application`
  (Commands/Queries, MediatR) → `Handlers` → Core; `Configurations`, `Infrastructure`, `Shared`; o envelope
  `{ success, message, errors, data }`; `TipoErroBehavior` + `TipoErroResultFilter` para 401/403/404/409; JWT;
  Swagger; limite de pedidos nas rotas sem login; `/versao`.
- **Diferenças do ClinicCloud, de propósito:**
  - o domínio fica num projeto à parte (`Rebrota.Core`, sem ASP.NET), e não em `Domain/` dentro da API: ele já existia,
    tem os testes e pode servir a um worker;
  - os repositórios do Core são classes concretas (sem `IXRepository`): os testes do Core usam banco de verdade, e os
    da API sobem a API inteira contra o banco (`WebApplicationFactory`). Interface só quando um teste pedir;
  - testes em xUnit (os 1.500 do Core já eram), sem Moq nem Testcontainers: o banco vem de `REBROTA_TESTE_BANCO`
    (docker compose local, serviço `postgis` no CI);
  - migrations com DbUp (como no protótipo), não scripts soltos;
  - erro de validação traz também `campos` (nome do campo → mensagem), porque o produtor vê o erro ao lado do campo.

## Consequências

Cada tela do protótipo vira rotas seguindo `docs/migracao.md`. O front depende só do contrato OpenAPI
(`/swagger/v1/swagger.json`), de onde gera os tipos.
