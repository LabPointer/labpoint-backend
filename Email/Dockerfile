# Serviço de e-mail do LabPoint (.NET Worker) pronto para a Discloud, como app TYPE=bot.
# Não abre porta: só fala com o banco (fila email_outbox, LISTEN/NOTIFY) e com o servidor SMTP.
# Contexto do build = raiz do repositório (onde ficam Email/, Config/, Core/ e Models/).
#   Local:     docker build -f Email/Dockerfile -t labpoint-email .
#   Discloud:  o script discloud/empacotar.ps1 (ou .sh) copia este arquivo para a raiz do .zip como "Dockerfile".

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Só os .csproj primeiro, para o restore ficar em cache enquanto as dependências não mudarem.
COPY Email/Email.csproj Email/
COPY Config/Config.csproj Config/
COPY Core/Core.csproj Core/
COPY Models/Models.csproj Models/
RUN dotnet restore Email/Email.csproj

COPY Email/ Email/
COPY Config/ Config/
COPY Core/ Core/
COPY Models/ Models/
# O appsettings.json real não é versionado: usa o .example como base (intervalos da fila, logs); banco, SMTP e
# Frontend:Url vêm das variáveis de ambiente do painel da Discloud, que têm prioridade sobre o arquivo.
RUN if [ ! -f Email/appsettings.json ]; then cp Email/appsettings.json.example Email/appsettings.json; fi \
    && dotnet publish Email/Email.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

# aspnet (e não runtime): o Core usa o Identity, que faz parte do ASP.NET Core.
FROM mcr.microsoft.com/dotnet/aspnet:10.0
# A Discloud roda o container como 1000:1000 e exige /app e /home/discloud com esse dono.
ENV DOTNET_ENVIRONMENT=Production \
    HOME=/home/discloud
WORKDIR /app
RUN mkdir -p /home/discloud && chown -R 1000:1000 /app /home/discloud
COPY --from=build --chown=1000:1000 /app/publish .
USER 1000
ENTRYPOINT ["dotnet", "Email.dll"]
