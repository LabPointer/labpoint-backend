using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Backend.Data;
using Backend.Handler;
using Backend.Services;
using Core.Data;
using Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Models;
using Models.Account;
using PostQuantum.AspNetCore;
using PostQuantum.Identity.DependencyInjection;
using PostQuantum.Identity.Tokens;
using PostQuantum.Jwt;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);
const string cookieOrPostQuantumScheme = "CookieOrPostQuantum";

var postQuantumSettings = builder.Configuration
    .GetSection("PostQuantumJwt")
    .Get<PostQuantumJwtSettings>() ?? new PostQuantumJwtSettings();

if (string.IsNullOrWhiteSpace(postQuantumSettings.Issuer)
    || string.IsNullOrWhiteSpace(postQuantumSettings.Audience)
    || string.IsNullOrWhiteSpace(postQuantumSettings.KeyId)
    || postQuantumSettings.LifetimeMinutes is < 1 or > 1440)
{
    throw new InvalidOperationException("A configuração PostQuantumJwt está incompleta ou inválida.");
}

var signingKeyValue = builder.Configuration["PostQuantumJwt:SigningPrivateKey"];
var usesEphemeralSigningKey = string.IsNullOrWhiteSpace(signingKeyValue);
if (usesEphemeralSigningKey && !builder.Environment.IsDevelopment())
{
    throw new InvalidOperationException(
        "Configure PostQuantumJwt:SigningPrivateKey com a chave privada ML-DSA-65 em Base64.");
}

using var signingKey = usesEphemeralSigningKey
    ? MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa65)
    : MLDsa.ImportMLDsaPrivateKey(
        MLDsaAlgorithm.MLDsa65,
        Convert.FromBase64String(signingKeyValue!));
using var verificationKey = MLDsa.ImportMLDsaPublicKey(
    MLDsaAlgorithm.MLDsa65,
    signingKey.ExportMLDsaPublicKey());

// Settings
builder.Services.Configure<FrontendSettings>(builder.Configuration.GetSection("Frontend"));
builder.Services.Configure<HolidaySettings>(builder.Configuration.GetSection("Holidays"));
builder.Services.Configure<PostQuantumJwtSettings>(builder.Configuration.GetSection("PostQuantumJwt"));

// Services
builder.Services.AddControllers()
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory = context =>
        {
            var errors = context.ModelState.Values
                .SelectMany(entry => entry.Errors)
                .Select(error => string.IsNullOrWhiteSpace(error.ErrorMessage)
                    ? "Valor inválido."
                    : error.ErrorMessage);

            throw new BadRequestException(string.Join(" ", errors));
        };
    });
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
// PostgreSQL (ConnectionStrings:DbConnection), registrado pelo projeto Core.
builder.Services.AddLabpointDatabase(builder.Configuration);

builder.Services
    .AddIdentity<AccountModel, IdentityRole>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.SignIn.RequireConfirmedEmail = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
        options.User.AllowedUserNameCharacters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ ";
    })
    .AddEntityFrameworkStores<AppDbContext>()
    .AddArgon2idPasswordHasherWithMigration<AccountModel>()
    .AddPostQuantumTokens<AccountModel>(options =>
    {
        options.SigningKey = signingKey;
        options.KeyId = postQuantumSettings.KeyId;
        options.Issuer = postQuantumSettings.Issuer;
        options.Audience = postQuantumSettings.Audience;
        options.Lifetime = TimeSpan.FromMinutes(postQuantumSettings.LifetimeMinutes);
    })
    .AddDefaultTokenProviders();

// A hospedagem (ex.: Discloud) termina o HTTPS no proxy e repassa a requisição ao app por HTTP, avisando o esquema original em
// X-Forwarded-Proto. Sem isso Request.IsHttps seria sempre false e os cookies não sairiam como Secure.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    // O IP do proxy da hospedagem não é fixo, então não dá para listá-lo em KnownProxies.
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

// Front (Vercel) e API (Discloud) ficam em sites diferentes: para o navegador aceitar e reenviar o cookie nas
// requisições cross-site (fetch com credentials: "include") ele precisa ser SameSite=None e Secure.
// Em Development (http://localhost) continua Lax/SameAsRequest, porque SameSite=None exige HTTPS.
var isDevelopment = builder.Environment.IsDevelopment();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "auth-session";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = isDevelopment ? SameSiteMode.Lax : SameSiteMode.None;
    options.Cookie.SecurePolicy = isDevelopment ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    options.ExpireTimeSpan = TimeSpan.FromDays(1);
    options.SlidingExpiration = true;

    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };
});

// Chaves do Data Protection (cookie de login e links de confirmação/redefinição de senha). Com
// DataProtection:KeysDirectory preenchido elas ficam nessa pasta e sobrevivem a reinícios e novos deploys
// (na Discloud: /home/discloud/keys, o volume persistente). Vazio = padrão do ASP.NET.
var keysDirectory = builder.Configuration["DataProtection:KeysDirectory"];
if (!string.IsNullOrWhiteSpace(keysDirectory))
    builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(keysDirectory));

// Padrão do Identity: 30 min. Com 1 min, bloquear uma conta ou trocar o cargo (que renovam o SecurityStamp)
// derruba/atualiza a sessão já aberta quase imediatamente.
builder.Services.Configure<SecurityStampValidatorOptions>(options =>
    options.ValidationInterval = TimeSpan.FromMinutes(1));

builder.Services
    .AddAuthentication()
    .AddPolicyScheme(cookieOrPostQuantumScheme, cookieOrPostQuantumScheme, options =>
    {
        options.ForwardDefaultSelector = context =>
        {
            var authorization = context.Request.Headers.Authorization.ToString();
            return authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                ? PostQuantumJwtBearerDefaults.AuthenticationScheme
                : IdentityConstants.ApplicationScheme;
        };
    })
    .AddPostQuantumJwtBearer(options =>
    {
        options.NameClaimType = "name";
        options.RoleClaimType = "role";
        options.ValidationParameters = new PqJwtValidationParameters
        {
            SignatureVerificationKey = verificationKey,
            ValidIssuer = postQuantumSettings.Issuer,
            ValidAudience = postQuantumSettings.Audience
        };
        options.Events.OnTokenValidated = async context =>
        {
            var principal = context.Principal;
            var identity = principal?.Identity as ClaimsIdentity;
            var subject = principal?.FindFirst("sub")?.Value;
            if (identity is null || string.IsNullOrWhiteSpace(subject))
            {
                context.Result = AuthenticateResult.Fail("O token não contém um usuário válido.");
                return;
            }

            var userManager = context.HttpContext.RequestServices.GetRequiredService<UserManager<AccountModel>>();
            var user = await userManager.FindByIdAsync(subject);
            if (user is null || !user.EmailConfirmed || await userManager.IsLockedOutAsync(user))
            {
                context.Result = AuthenticateResult.Fail("A conta não está mais disponível.");
                return;
            }

            foreach (var claim in identity.FindAll(ClaimTypes.NameIdentifier).ToArray())
                identity.RemoveClaim(claim);

            identity.AddClaim(new Claim(ClaimTypes.NameIdentifier, user.Id));

            foreach (var nameClaim in identity.FindAll("name").ToArray())
                identity.RemoveClaim(nameClaim);
            identity.AddClaim(new Claim("name", user.UserName ?? string.Empty));

            foreach (var roleClaim in identity.FindAll("role").ToArray())
                identity.RemoveClaim(roleClaim);

            var roles = await userManager.GetRolesAsync(user);
            foreach (var role in roles)
                identity.AddClaim(new Claim("role", role));
        };
    });
builder.Services.AddAuthorization(options =>
{
    options.DefaultPolicy = new AuthorizationPolicyBuilder(cookieOrPostQuantumScheme)
        .RequireAuthenticatedUser()
        .Build();
});
builder.Services.AddScoped<IAccountService, AccountService>();
builder.Services.AddSingleton<IBackgroundTaskService>(new BackgroundTaskService(capacity: 200));
builder.Services.AddHostedService<QueueService>();
// E-mails: o backend só grava na fila email_outbox; o envio (SMTP) é feito pelo serviço Email.
builder.Services.AddScoped<EmailQueue>();
builder.Services.AddScoped<IEmailQueue>(sp => sp.GetRequiredService<EmailQueue>());
builder.Services.AddScoped<IEmailSender<AccountModel>>(sp => sp.GetRequiredService<EmailQueue>());
builder.Services.AddScoped<ISubjectService, SubjectService>();
builder.Services.AddScoped<IResourceService, ResourceService>();
builder.Services.AddScoped<ISpaceService, SpaceService>();
builder.Services.AddScoped<ISpaceReserveService, SpaceReserveService>();
builder.Services.AddScoped<IResourceReserveService, ResourceReserveService>();
builder.Services.AddScoped<IScheduleService, ScheduleService>();
builder.Services.AddScoped<IReportService, ReportService>();
builder.Services.AddScoped<IReserveUsageService, ReserveUsageService>();
builder.Services.AddScoped<ReserveUsageScheduler>();
// Fins de semana e feriados bloqueados: feriados por ano (BrasilAPI + cálculo local) guardados no banco e em cache.
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient(HolidayProvider.HttpClientName, client =>
{
    client.BaseAddress = new Uri("https://brasilapi.com.br/");
    client.Timeout = TimeSpan.FromSeconds(5);
});
builder.Services.AddSingleton<IHolidayProvider, HolidayProvider>();
builder.Services.AddScoped<ICalendarService, CalendarService>();
// Check-in/check-out: cria as sessões do dia e marca ausências/check-outs vencidos (1 min).
// Os e-mails com os links de check-in/check-out são agendados e enviados pelo serviço Email.
builder.Services.AddHostedService<ReserveUsageWorker>();

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
{
    if (allowedOrigins.Contains("*"))
    {
        policy
            .SetIsOriginAllowed(_ => true)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    }
    else
    {
        policy
            .WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    }
}));

builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();

var app = builder.Build();

if (usesEphemeralSigningKey)
{
    app.Logger.LogWarning(
        "PostQuantumJwt está usando uma chave ML-DSA-65 efêmera de desenvolvimento; tokens deixarão de validar ao reiniciar a API.");
}

// Precisa vir antes de todo o resto para o esquema/IP originais valerem nos middlewares seguintes.
app.UseForwardedHeaders();

app.UseExceptionHandler();

/* Usar apenas em caso da chave for comprometida
var keyService = app.Services.GetRequiredService<IKeyManager>();
keyService.CreateNewKey(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(90));
keyService.RevokeAllKeys(DateTimeOffset.UtcNow, reason: "Chave comprometida");
*/

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi("/openapi/{documentName}.json");
    app.UseSwaggerUI(options =>
    {
        options.RoutePrefix = "swagger";
        options.SwaggerEndpoint("/openapi/v1.json", "OpenAPI V1");
    });
    app.UseReDoc(options => { options.SpecUrl("/openapi/v1.json"); });
    app.MapScalarApiReference("/scalar");
}

app.UseCors();

app.UseHttpsRedirection();

app.UseAuthentication();

app.UseAuthorization();

app.MapControllers();

using (var scope = app.Services.CreateScope())
{
    var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

    if (await context.Database.CanConnectAsync())
    {
        Console.WriteLine("PostgreSql connected!!");
        // Enum roles
        await IdentitySeeder.SeedRolesAsync(scope.ServiceProvider);

        if (app.Environment.IsDevelopment())
        {
            await DevelopmentDataSeeder.SeedAsync(context);
        }
    }
    else
    {
        Console.WriteLine("PostgreSql connection failed!");
    }
}

app.Run();