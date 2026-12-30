# syntax=docker/dockerfile:1.7
# Imagens da API e do worker. Contexto: a raiz do monorepo (a base Foundation.* entra por referência direta).
#
#   docker build -f apps/templateapp/api/Dockerfile --target api    -t templateapp-api    .
#   docker build -f apps/templateapp/api/Dockerfile --target worker -t templateapp-worker .
#
# Base chiseled: sem shell nem gerenciador de pacotes, roda como usuário sem privilégio.
# A variante -extra traz ICU e fuso horário (datas e textos em pt-BR).

ARG DOTNET_SDK=mcr.microsoft.com/dotnet/sdk:10.0
ARG DOTNET_RUNTIME=mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra

FROM ${DOTNET_SDK} AS build
WORKDIR /repo
COPY .editorconfig global.json ./
COPY backend/ backend/
COPY apps/templateapp/api/ apps/templateapp/api/
WORKDIR /repo/apps/templateapp/api
ARG VERSION=0.0.0-local
# O contrato OpenAPI é gerado e conferido no CI; aqui não sobe o app para gerá-lo.
RUN dotnet publish src/TemplateApp.Api/TemplateApp.Api.csproj -c Release -o /out/api \
      -p:OpenApiGenerateDocuments=false -p:InformationalVersion=${VERSION} \
 && dotnet publish src/TemplateApp.Worker/TemplateApp.Worker.csproj -c Release -o /out/worker \
      -p:InformationalVersion=${VERSION}

FROM ${DOTNET_RUNTIME} AS api
WORKDIR /app
COPY --from=build /out/api ./
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "TemplateApp.Api.dll"]

FROM ${DOTNET_RUNTIME} AS worker
WORKDIR /app
COPY --from=build /out/worker ./
ENTRYPOINT ["dotnet", "TemplateApp.Worker.dll"]
