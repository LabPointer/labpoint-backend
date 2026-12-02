# Imagem única do LabPoint para a Discloud: publica a API (Backend) e o serviço de e-mail (Email) em Release e
# roda um deles conforme o CMD no fim do arquivo. Os dois apps da Discloud enviam este mesmo Dockerfile
# (MAIN=Dockerfile): para o app de e-mail, troque o CMD da API pelo do e-mail antes de enviar.
#   Local: docker build -t labpoint .

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Só a solução e os .csproj primeiro, para o restore ficar em cache enquanto as dependências não mudarem.
COPY Labpoint.slnx .
COPY Backend/Backend.csproj Backend/
COPY Config/Config.csproj Config/
COPY Core/Core.csproj Core/
COPY DTOs/DTOs.csproj DTOs/
COPY Email/Email.csproj Email/
COPY Models/Models.csproj Models/
RUN dotnet restore Labpoint.slnx

COPY Backend/ Backend/
COPY Config/ Config/
COPY Core/ Core/
COPY DTOs/ DTOs/
COPY Email/ Email/
COPY Models/ Models/
# O appsettings.json real não vai para a Discloud: o .example é a base, e segredos e valores por ambiente vêm das
# variáveis de ambiente do painel, que têm prioridade sobre o arquivo.
RUN for app in Backend Email; do \
        [ -f $app/appsettings.json ] || cp $app/appsettings.json.example $app/appsettings.json; \
    done
# Pastas separadas: os dois apps têm o próprio appsettings.json.
RUN dotnet publish Backend/Backend.csproj -c Release -o /app/Backend /p:UseAppHost=false \
    && dotnet publish Email/Email.csproj -c Release -o /app/Email /p:UseAppHost=false

# aspnet (e não runtime): o Email também usa o Identity, que faz parte do ASP.NET Core.
FROM mcr.microsoft.com/dotnet/aspnet:10.0
# O Npgsql do Email carrega a libgssapi_krb5 (GSSAPI/Kerberos), que não vem na imagem aspnet.
RUN apt-get update \
    && apt-get install -y --no-install-recommends libgssapi-krb5-2 \
    && rm -rf /var/lib/apt/lists/*
# A Discloud roda o container como 1000:1000 e /home/discloud é o volume persistente (chaves do Data Protection).
# Host e porta da API vêm do "Urls" do appsettings (http://0.0.0.0:8080); ASPNETCORE_HTTP_PORTS vazio evita o
# aviso "Overriding HTTP_PORTS".
ENV ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS= \
    HOME=/home/discloud
WORKDIR /app
COPY --from=build --chown=1000:1000 /app .
RUN mkdir -p /home/discloud && chown 1000:1000 /app /home/discloud
USER 1000
EXPOSE 8080
# Cada app roda de dentro da própria pasta: o .NET procura o appsettings.json na pasta atual. Para o e-mail, comente
# as duas linhas da API e descomente as duas do e-mail.
WORKDIR /app/Backend
CMD ["dotnet", "Backend.dll"]
# WORKDIR /app/Email
# CMD ["dotnet", "Email.dll"]
