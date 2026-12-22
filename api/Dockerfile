FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet publish src/SecurePolicyHub.Api/SecurePolicyHub.Api.csproj -c Release -o /app/api -p:OpenApiGenerateDocuments=false \
 && dotnet publish src/SecurePolicyHub.Migrator/SecurePolicyHub.Migrator.csproj -c Release -o /app/migrator

# Prepares the database and exits. The only container that knows the owner's password.
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS migrator
WORKDIR /app
COPY --from=build /app/migrator .
USER $APP_UID
ENTRYPOINT ["dotnet", "SecurePolicyHub.Migrator.dll"]

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS api
WORKDIR /app
COPY --from=build /app/api .
# A new volume takes over the owner of the directory it is mounted on.
RUN mkdir -p /data/documents && chown $APP_UID /data/documents
# The base image defines this unprivileged user.
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "SecurePolicyHub.Api.dll"]
