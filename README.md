# Labpoint API

Backend para do Labpoint, sistema de reservas de laboratórios.

> [!WARNING]
> Versão recomendada do [.NET](https://dotnet.microsoft.com/pt-br/download) é 10 LTS ou superior

> [!WARNING]
> Para o banco de dados, recomendo baixar o [Docker](https://www.docker.com/) ou [Postgres](https://www.postgresql.org/)
>
> Caso esteja usando o postgre nativo, nao se esqueça de configurar as credencias de acesso em `./src/main/resources/application.json`

# Iniciando

```bash
dotnet restore
dotnet run
```

## Scripts

- `dotnet restore` - Limpa o projeto e instala as dependências
- `dotnet run` - Inicia o servidor de desenvolvimento
- `dotnet build` - Cria o arquivo dll do projeto
- `dotnet test` - Executa os testes do projeto
- `dotnet run --environment=Production` - Inicia o servidor de desenvolvimento com o perfil para prod
- `dotnet build --environment=Production` - Cria o arquivo dll do projeto com o perfil para prod
- `dotnet run --environment=Development` - Inicia o servidor de desenvolvimento com o perfil para dev
- `dotnet build --environment=Development` - Cria o arquivo dll do projeto com o perfil para dev

Abra http://localhost:8080/scalar no seu navegador para ver a documentação das rotas. 

Abra http://localhost:8080/openapi/v1.json no seu navegador para ver a documentação das rotas em formato JSON. 

Abra http://localhost:8080/swagger no seu navegador para ver a documentação das rotas em formato Swagger UI.

## Migrations

- `dotnet ef migrations add [nome da migration]` - Cria uma nova migration
- `dotnet ef database update` - Atualiza o banco de dados com as migrations pendentes
- `dotnet ef migrations remove` - Remove a última migration criada
- `dotnet ef migrations list` - Lista todas as migrations do projeto
- `dotnet ef migrations script` - Gera um script SQL com todas as migrations pendentes
- `dotnet ef migrations script [nome da migration]` - Gera um script SQL com a migration especificada
- `dotnet ef database drop --force` - Deleta o banco de dados

## Packages

- [.NET](https://dotnet.microsoft.com/pt-br/download)

## appsettings

Backend e Email seguem o mesmo padrão (os arquivos reais são ignorados pelo git; copie dos `.example`):

- `appsettings.json`: base, vale em todos os ambientes (feriados, logs, CORS e URLs de produção, banco).
- `appsettings.Development.json`: só o que muda no desenvolvimento (banco local, `http://localhost:3000`, SMTP de
  teste no Email). O Backend roda em Development pelo perfil `http`; o Email, pelo `Email/Properties/launchSettings.json`.
- O Backend e o Email apontam para o mesmo banco (`ConnectionStrings:DbConnection`).
- O SMTP só existe no Email (o Backend não envia e-mails). Senhas ficam nos arquivos reais ou em variáveis de ambiente,
  nunca nos `.example`.

## Banco de dados

O LabPoint usa só PostgreSQL (18 ou superior, por causa do `uuidv7()`), configurado em `ConnectionStrings:DbConnection`
no Backend e no Email. Para desenvolver, suba o banco com `docker compose up -d db`. As migrations ficam em
`Backend/Migrations`.

## Autenticação pós-quântica

O login continua emitindo o cookie Identity usado pelo frontend e também devolve um bearer token ML-DSA-65.
Endpoints `[Authorize]` aceitam um dos dois; quando a requisição inclui `Authorization: Bearer`, esse esquema é
priorizado. As roles e a situação da conta do bearer são revalidadas no PostgreSQL em cada requisição protegida.

No início de cada processo, a API gera aleatoriamente uma chave ML-DSA-65 em memória; não é necessário criar,
enviar ou configurar um arquivo PEM. Tokens bearer deixam de validar quando a API reinicia ou é reimplantada, e
réplicas diferentes geram chaves incompatíveis. Portanto, essa configuração é adequada apenas enquanto houver uma
única instância e for aceitável que reinícios invalidem os tokens ativos.

`PostQuantumJwt:Issuer`, `Audience`, `KeyId` e `LifetimeMinutes` podem ser definidos por configuração; o padrão do
token é 15 minutos.
O token não precisa de migration no PostgreSQL. Esses JWTs ML-DSA-65 são destinados a sistemas que controlam o
emissor e o validador, não a provedores JWT/OIDC genéricos. Em Linux, o runtime precisa de OpenSSL 3.5 ou superior;
os Dockerfiles do backend usam .NET 10 Alpine 3.24 para fornecer essa versão. O `DataProtection:KeysDirectory`
configurado no Docker (`/app/data-protection-keys`) é separado da chave ML-DSA e protege os cookies do Identity.
Esse diretório fica no filesystem do container; se ele for destruído ou reimplantado, as sessões de cookie também
podem ser invalidadas. Para manter cookies entre deploys, configure `DataProtection__KeysDirectory` para um volume
persistente acessível no container e remova configurações antigas que apontem para diretórios inacessíveis.

## Projeto `Core`

Class library com o que é comum ao Backend e ao serviço de e-mail: `AppDbContext` e o registro do banco
(`AddLabpointDatabase`), `BrazilClock`, `UsageTokens` (links de check-in/check-out), `TextSearch` e a fila de
e-mails (`Core.Email.EmailOutbox`).

## Serviço de e-mail (`Email/`)

O backend não envia e-mails: ele grava cada pedido na tabela `email_outbox` e avisa com `NOTIFY email_outbox`.
O projeto `Email` (um .NET Worker separado) escuta essa fila, monta o HTML a partir de `Email/Templates`, envia por
SMTP (com novas tentativas) e agenda os avisos de check-in e check-out.

- Local: `cd Email && dotnet run` (usa a seção `Smtp` do `appsettings` do próprio projeto ou variáveis de ambiente;
  com `Smtp:Host` vazio, em Development o e-mail só é escrito no log).
- Docker: `docker compose up -d --build email` (credenciais via `SMTP_HOST`, `SMTP_USER`, `SMTP_PASSWORD`,
  `SMTP_FROM_ADDRESS` no ambiente ou num `.env` não versionado).
- Cada aviso de check-in/check-out fica ligado à sessão (`email_outbox.fk_usage_id`) e vence no fim da janela
  (`expires_at`): se o serviço ficar fora do ar até lá, o aviso não é enviado e fica com status 3 (Expirado).
  O Gerenciar check-out mostra a situação dos avisos de cada sessão.
- Configuração em `EmailService`: `OutboxPollSeconds`, `BatchSize`, `MaxAttempts`, `UsageScanSeconds`,
  `CheckInEmailMinutesBeforeWindow` (15) e `CheckOutEmailMinutesBeforeWindow` (0).

## Deploy na Discloud

Backend e serviço de e-mail sobem como dois apps separados (a Discloud não roda `docker compose`). Os Dockerfiles,
os `discloud.config`, o script que gera os .zip e as variáveis de ambiente de cada app estão em
[`discloud/README.md`](discloud/README.md).
