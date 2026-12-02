# API do LabPoint (ASP.NET Core) pronta para a Discloud, como app TYPE=site.
# Contexto do build = raiz do repositório (onde ficam Backend/, Config/, Core/, DTOs/ e Models/).
#   Local:     docker build -f Backend/Dockerfile -t labpoint-backend .
#   Discloud:  o script discloud/empacotar.ps1 (ou .sh) copia este arquivo para a raiz do .zip como "Dockerfile".

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Só os .csproj primeiro, para o restore ficar em cache enquanto as dependências não mudarem.
COPY Backend/Backend.csproj Backend/
COPY Config/Config.csproj Config/
COPY Core/Core.csproj Core/
COPY DTOs/DTOs.csproj DTOs/
COPY Models/Models.csproj Models/
RUN dotnet restore Backend/Backend.csproj

COPY Backend/ Backend/
COPY Config/ Config/
COPY Core/ Core/
COPY DTOs/ DTOs/
COPY Models/ Models/
# O Backend.csproj referencia ..\.dockerignore, que o Docker não copia para a imagem.
# O appsettings.json real não é versionado: usa o .example como base (feriados, logs, CORS); o que é segredo ou muda
# por ambiente vem das variáveis de ambiente do painel da Discloud, que têm prioridade sobre o arquivo.
RUN touch .dockerignore \
    && if [ ! -f Backend/appsettings.json ]; then cp Backend/appsettings.json.example Backend/appsettings.json; fi \
    && dotnet publish Backend/Backend.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
# A Discloud roda o container como 1000:1000. /home/discloud é o volume persistente: o HOME aponta para lá para o
# ASP.NET guardar as chaves do Data Protection (cookies de login e links de confirmação/redefinição de senha) e elas
# continuarem válidas depois de reiniciar ou republicar o app.
# Host e porta vêm do "Urls" do appsettings.json (http://0.0.0.0:8080). ASPNETCORE_HTTP_PORTS vazio só apaga o
# padrão da imagem base, que senão gera um aviso de "Overriding HTTP_PORTS" a cada inicialização.
ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS= \
    HOME=/home/discloud
WORKDIR /app
RUN mkdir -p /home/discloud && chown -R 1000:1000 /app /home/discloud
COPY --from=build --chown=1000:1000 /app/publish .
USER 1000
EXPOSE 8080
ENTRYPOINT ["dotnet", "Backend.dll"]
