FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build

WORKDIR /src

COPY . .
RUN [ -f Email/appsettings.json ] || cp Email/appsettings.json.example Email/appsettings.json
RUN dotnet publish Email -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0

WORKDIR /app

COPY --from=build --chown=1000:1000 /app .
RUN mkdir -p /home/discloud && chown 1000:1000 /app /home/discloud

USER 1000

CMD ["dotnet", "Email.dll"]
