FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build

WORKDIR /src

COPY . .
RUN [ -f Backend/appsettings.json ] || cp Backend/appsettings.json.example Backend/appsettings.json
RUN dotnet publish Backend -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0

WORKDIR /app

COPY --from=build --chown=1000:1000 /app .
RUN mkdir -p /home/discloud && chown 1000:1000 /app /home/discloud

USER 1000

EXPOSE 8080

CMD ["dotnet", "Backend.dll"]
