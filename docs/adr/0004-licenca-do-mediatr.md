# Licença do MediatR

- **Status:** Padrão provisório (decisão comercial pendente)
- **Data:** 2026-12-11

## Contexto

O ClinicCloud-api usa o MediatR 14 (licença comercial desde a versão 13, com chave; há uma licença gratuita para empresa pequena, conforme os termos
atuais da Lucky Penny Software, que convém conferir).
A API do Rebrota segue a mesma estrutura.

## Decisão

MediatR 14.2.0, a mesma versão do ClinicCloud. A chave vem do ambiente (`MediatR__LicenseKey`), nunca do repositório;
sem ela, a biblioteca funciona e avisa no log.

## Consequências

Pedir a chave (Community, se o Rebrota se enquadrar) antes de publicar. Se a licença não servir, trocar por um
despachante próprio é pequeno: os handlers só implementam `IRequestHandler` e o pipeline só tem o `TipoErroBehavior`.
