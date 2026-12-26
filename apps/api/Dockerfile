# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:10.0.404-noble@sha256:cf3f65c82e25016f002204a1940137934f5a368b4fa7084b6b744b08a4832eff AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Build.targets Directory.Packages.props .editorconfig ./
COPY apps/api/src/ apps/api/src/

FROM build AS publish-api
RUN --mount=type=cache,id=nuget,target=/root/.nuget/packages,sharing=locked \
    dotnet publish apps/api/src/Demo.Api/Demo.Api.csproj -c Release -o /app -p:OpenApiGenerateDocuments=false \
    && mkdir /keys /blobs

FROM build AS publish-worker
RUN --mount=type=cache,id=nuget,target=/root/.nuget/packages,sharing=locked \
    dotnet publish apps/api/src/Demo.Worker/Demo.Worker.csproj -c Release -o /app \
    && mkdir /blobs

FROM build AS publish-seed
RUN --mount=type=cache,id=nuget,target=/root/.nuget/packages,sharing=locked \
    dotnet publish apps/api/src/Demo.Seed/Demo.Seed.csproj -c Release -o /app

FROM build AS bundle-migrations
COPY dotnet-tools.json ./
RUN --mount=type=cache,id=nuget,target=/root/.nuget/packages,sharing=locked \
    dotnet tool restore \
    && dotnet restore apps/api/src/Demo.Data/Demo.Data.csproj \
    && dotnet ef migrations bundle --project apps/api/src/Demo.Data --startup-project apps/api/src/Demo.Data \
        --configuration Release --output /bundle/efbundle

FROM mcr.microsoft.com/dotnet/aspnet:10.0.16-noble-chiseled-extra@sha256:d423e62cc92855b5bfcd0ddde7d03d11731d5e689ec82f7e93a1756302a400a8 AS api
WORKDIR /app
COPY --from=publish-api /app .
# Empty folders owned by the app user, so the Compose volumes mounted here start writable for it.
COPY --from=publish-api --chown=$APP_UID:$APP_UID /keys /keys
COPY --from=publish-api --chown=$APP_UID:$APP_UID /blobs /blobs
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Demo.Api.dll"]

FROM mcr.microsoft.com/dotnet/runtime:10.0.16-noble-chiseled-extra@sha256:9f6e8a4538c9480e1b8c5708ca42ab7396bfee0f7cbe4b823573b6280998a817 AS worker
WORKDIR /app
COPY --from=publish-worker /app .
COPY --from=publish-worker --chown=$APP_UID:$APP_UID /blobs /blobs
USER $APP_UID
ENTRYPOINT ["dotnet", "Demo.Worker.dll"]

FROM mcr.microsoft.com/dotnet/runtime:10.0.16-noble-chiseled-extra@sha256:9f6e8a4538c9480e1b8c5708ca42ab7396bfee0f7cbe4b823573b6280998a817 AS migrate
WORKDIR /app
COPY --from=bundle-migrations /bundle/efbundle .
USER $APP_UID
ENTRYPOINT ["./efbundle"]

FROM mcr.microsoft.com/dotnet/runtime:10.0.16-noble-chiseled-extra@sha256:9f6e8a4538c9480e1b8c5708ca42ab7396bfee0f7cbe4b823573b6280998a817 AS seed
WORKDIR /app
COPY --from=publish-seed /app .
USER $APP_UID
ENTRYPOINT ["dotnet", "Demo.Seed.dll"]
