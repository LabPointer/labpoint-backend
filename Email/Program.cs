using Core.Data;
using Email;
using Services;

// Serviço de e-mail do LabPoint: envia o que o backend coloca na fila email_outbox e agenda os avisos de
// check-in/check-out. Não expõe HTTP: o único ponto de contato com o backend é o banco PostgreSQL.
var builder = Host.CreateApplicationBuilder(args);

builder.Services.Configure<SmtpSettings>(builder.Configuration.GetSection("Smtp"));
builder.Services.Configure<FrontendSettings>(builder.Configuration.GetSection("Frontend"));
builder.Services.Configure<EmailServiceSettings>(builder.Configuration.GetSection("EmailService"));

builder.Services.AddLabpointDatabase(builder.Configuration);
builder.Services.AddSingleton<SmtpMailer>();
builder.Services.AddHostedService<OutboxDispatcher>();
builder.Services.AddHostedService<UsageEmailScheduler>();

builder.Build().Run();
