FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build

WORKDIR /src

COPY . .
RUN [ -f Backend/appsettings.json ] || cp Backend/appsettings.json.example Backend/appsettings.json
RUN dotnet publish Backend -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine3.24
RUN apk add --no-cache krb5-libs

WORKDIR /app

COPY --from=build --chown=1000:1000 /app .
RUN mkdir -p /app/data-protection-keys && chown 1000:1000 /app /app/data-protection-keys
ENV DataProtection__KeysDirectory=/app/data-protection-keys

USER 1000

EXPOSE 8080

CMD ["dotnet", "Backend.dll"]
