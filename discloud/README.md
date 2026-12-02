# Deploy na Discloud

A Discloud não roda `docker compose`, então o LabPoint sobe como **dois apps separados**, cada um com o próprio
`Dockerfile` e `discloud.config`. Os dois usam o mesmo banco PostgreSQL (ex.: Neon) e não conversam entre si por
rede: o Backend grava os e-mails na tabela `email_outbox` e avisa com `NOTIFY`; o Email escuta com `LISTEN` e envia
por SMTP.

| App | Dockerfile | discloud.config | Tipo | Porta | RAM |
| --- | --- | --- | --- | --- | --- |
| API (`Backend/`) | `Backend/Dockerfile` | `discloud/backend/discloud.config` | `site` (precisa do plano Platinum) | 8080 | 512 MB |
| E-mail (`Email/`) | `Email/Dockerfile` | `discloud/email/discloud.config` | `bot` (worker, sem porta) | nenhuma | 256 MB |

O Email é um worker sem HTTP, por isso é `TYPE=bot`: a Discloud só exige a porta 8080 de apps `site`.

## 1. Gerar os .zip

A Discloud procura `Dockerfile` e `discloud.config` na raiz do que for enviado, e os dois apps precisam do código de
`Config/`, `Core/` e `Models/`. Os scripts montam um .zip por app com o código do repositório e, na raiz, o
Dockerfile e o discloud.config daquele app:

```powershell
# Windows (PowerShell), na raiz do repositório
powershell -ExecutionPolicy Bypass -File discloud\empacotar.ps1            # os dois
powershell -ExecutionPolicy Bypass -File discloud\empacotar.ps1 backend    # só a API
```

```bash
# Linux/macOS/Git Bash (precisa de zip)
sh discloud/empacotar.sh            # ou: sh discloud/empacotar.sh email
```

Saída: `dist/discloud/labpoint-backend.zip` e `dist/discloud/labpoint-email.zip`.

- Entram os arquivos versionados e os novos que o `.gitignore` não ignora. Os `appsettings.json` reais (com senhas),
  `bin/`, `obj/` e `*.db` ficam de fora; na imagem, o `appsettings.json.example` vira o `appsettings.json` base.
- Antes do primeiro envio, troque o `ID` em `discloud/backend/discloud.config` pelo subdomínio que quiser
  (`ID=labpoint-api` → `https://labpoint-api.discloud.app`).

Envie cada .zip como um app novo (painel → *Add app*, ou `/up` no bot da Discloud). Para atualizar, gere o .zip de
novo e use *Commit* no app correspondente.

## 2. Banco (Neon)

- Crie o projeto do Neon com **PostgreSQL 18**: as migrations usam `uuidv7()`, que só existe a partir da versão 18.
- Use a **connection string direta** (host sem `-pooler`) no Email: o `LISTEN` não funciona pelo pooler do Neon
  (PgBouncer em modo transação). No Backend a direta também é a opção mais simples; a do pooler funciona se precisar
  de mais conexões.
- Formato para o .NET (Npgsql), não a URL `postgresql://...` que o Neon mostra:
  `Host=ep-xxx.sa-east-1.aws.neon.tech;Port=5432;Database=neondb;Username=neondb_owner;Password=...;SSL Mode=Require`
- O Backend **não aplica migrations ao subir**. Aplique da sua máquina antes do primeiro deploy e a cada migration
  nova:

  ```bash
  dotnet ef database update --project Backend --context AppDbContext --connection "<connection string direta>"
  ```

## 3. Variáveis de ambiente

Configure no painel da Discloud, em cada app. No .NET, `__` (dois sublinhados) separa as seções do appsettings, e
as variáveis têm prioridade sobre o `appsettings.json`.

### API (Backend)

| Variável | Obrigatória | Exemplo / padrão | Para quê |
| --- | --- | --- | --- |
| `ConnectionStrings__DbConnection` | sim | `Host=...neon.tech;...;SSL Mode=Require` | Banco PostgreSQL |
| `Frontend__Url` | sim | `https://labpoint.vercel.app` | Links nos e-mails de confirmação e redefinição de senha |
| `Cors__AllowedOrigins__0` | sim | `https://labpoint.vercel.app` | Origem do frontend liberada no CORS (adicione `__1`, `__2`... para mais) |
| `Holidays__State` | não | `GO` (padrão) | UF dos feriados estaduais |
| `DataProtection__KeysDirectory` | recomendada | `/home/discloud/keys` | Guarda as chaves de login e dos links de senha no volume persistente; sem ela, todos são deslogados a cada deploy |
| `ASPNETCORE_ENVIRONMENT` | não | `Production` (padrão) | Ambiente; não use `Development` em produção |

Host e porta vêm do `"Urls": "http://0.0.0.0:8080"` do `appsettings.json` (a Discloud exige 8080); para trocar, use a
variável `Urls`.

### E-mail (Email)

| Variável | Obrigatória | Exemplo / padrão | Para quê |
| --- | --- | --- | --- |
| `ConnectionStrings__DbConnection` | sim | connection string **direta** (sem `-pooler`) | Mesmo banco do Backend; precisa de `LISTEN` |
| `Frontend__Url` | sim | `https://labpoint.vercel.app` | Links de check-in e check-out nos e-mails |
| `Smtp__Host` | sim | `smtp.gmail.com` | Servidor SMTP (vazio em produção = o envio falha) |
| `Smtp__Port` | não | `587` (padrão) | Porta SMTP |
| `Smtp__User` | sim* | `labpoint@exemplo.com` | Usuário SMTP (*se o servidor exigir login) |
| `Smtp__Password` | sim* | senha de app | Senha SMTP |
| `Smtp__FromAddress` | sim | `labpoint@exemplo.com` | Remetente |
| `Smtp__FromName` | não | `Labpoint` (padrão) | Nome do remetente |
| `DOTNET_ENVIRONMENT` | não | `Production` (padrão) | Ambiente |

Ajustes opcionais da fila (padrões no `Email/appsettings.json.example`): `EmailService__OutboxPollSeconds`,
`EmailService__BatchSize`, `EmailService__MaxAttempts`, `EmailService__UsageScanSeconds`,
`EmailService__CheckInEmailMinutesBeforeWindow`, `EmailService__CheckOutEmailMinutesBeforeWindow`.

## 4. Observações

- A Discloud roda os containers como `1000:1000`; os Dockerfiles já deixam `/app` e `/home/discloud` com esse dono.
- `/home/discloud` é o volume persistente. Com `DataProtection__KeysDirectory=/home/discloud/keys`, o Backend guarda lá
  as chaves do Data Protection, então login e links de confirmação/redefinição de senha continuam válidos depois de
  reiniciar ou republicar.
- Depois do primeiro deploy do Email, confira no log se aparece `Escutando o canal email_outbox` e mande um e-mail de
  teste (ex.: "esqueci a senha"). Se o envio der timeout, a saída SMTP pode estar bloqueada na Discloud: teste a porta
  465 (`Smtp__Port=465`) ou use um provedor com porta alternativa (ex.: 2525).
- A mensagem `Cannot load library libgssapi_krb5.so.2` no log do Email é inofensiva (o Npgsql testa Kerberos, que o
  LabPoint não usa).
