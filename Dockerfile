# syntax=docker/dockerfile:1
# Imagem de produção da API. Build: docker build --build-arg VERSAO_SHA=$(git rev-parse --short HEAD) -t rebrota-api .
# O job Python (pipeline/) roda fora desta imagem (cron do Render), gravando no mesmo banco.

# --- Compilação -------------------------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS compilacao
ARG VERSAO_SHA=local
WORKDIR /src

COPY Directory.Build.props global.json Rebrota.slnx ./
COPY src/Rebrota.Core/Rebrota.Core.csproj src/Rebrota.Core/
COPY src/Rebrota.Api/Rebrota.Api.csproj src/Rebrota.Api/
RUN dotnet restore src/Rebrota.Api/Rebrota.Api.csproj

COPY src/ src/
COPY db/ db/
RUN dotnet publish src/Rebrota.Api/Rebrota.Api.csproj -c Release -o /app --no-restore "/p:VersaoSha=${VERSAO_SHA}"

# --- Execução -----------------------------------------------------------------------------------
# Imagem completa (não a chiseled): inclui fusos horários (America/Bahia) e ICU para o pt-BR
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS execucao
WORKDIR /app
# libgssapi-krb5-2: biblioteca que o Npgsql procura ao conectar
# tesseract-ocr e o português: lê os prints de cotação no "Lançar o dia" (chamado como programa, sem pacote NuGet)
RUN apt-get update \
    && apt-get install -y --no-install-recommends libgssapi-krb5-2 tesseract-ocr tesseract-ocr-por \
    && rm -rf /var/lib/apt/lists/*
# GC de estação de trabalho: no plano de 512 MB o GC de servidor reserva memória demais
ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_gcServer=0
COPY --from=compilacao /app .

USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Rebrota.Api.dll"]
