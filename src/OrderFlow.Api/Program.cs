using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using OrderFlow.Api.Auth;
using OrderFlow.Api.BackgroundServices;
using OrderFlow.Api.Endpoints;
using OrderFlow.Application.Abstractions;
using OrderFlow.Application.Events;
using OrderFlow.Application.Messaging;
using OrderFlow.Application.Orders;
using OrderFlow.Infrastructure.Messaging;
using OrderFlow.Infrastructure.Outbox;
using OrderFlow.Infrastructure.Persistence;

const long maxRequestBodyBytes = 64 * 1024;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(options =>
    options.Limits.MaxRequestBodySize = maxRequestBodyBytes);

builder.Services.AddDbContext<OrdersDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("OrdersDb")));

builder.Services.AddSingleton<IIntegrationEventMapper, OrderSubmittedEventMapper>();
builder.Services.AddSingleton<IIntegrationEventMapper, OrderReservedEventMapper>();
builder.Services.AddSingleton<IIntegrationEventMapper, OrderCancelledEventMapper>();
builder.Services.AddSingleton<IOrderEventsPublisher, LoggingOrderEventsPublisher>();
builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
builder.Services.AddScoped<OutboxRelay>();
if (!builder.Environment.IsEnvironment("Testing"))
    builder.Services.AddHostedService<OutboxRelayWorker>();
builder.Services.AddScoped<IOrdersUnitOfWork>(sp => sp.GetRequiredService<OrdersDbContext>());
builder.Services.AddScoped<SubmitOrderHandler>();
builder.Services.AddScoped<GetOrderByIdQueryHandler>();
builder.Services.AddScoped<MarkOrderReservedHandler>();
builder.Services.AddScoped<CancelOrderHandler>();

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer();

builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IConfiguration>((options, configuration) =>
    {
        var jwt = configuration.GetSection("Jwt");
        var issuer = jwt["Issuer"];
        var audience = jwt["Audience"];
        var signingKey = jwt["SigningKey"];

        if (string.IsNullOrWhiteSpace(issuer) ||
            string.IsNullOrWhiteSpace(audience) ||
            string.IsNullOrWhiteSpace(signingKey))
        {
            throw new InvalidOperationException(
                "Jwt configuration is required: Jwt:Issuer, Jwt:Audience, Jwt:SigningKey.");
        }

        if (Encoding.UTF8.GetByteCount(signingKey) < 32)
            throw new InvalidOperationException("Jwt:SigningKey must be at least 32 bytes long.");

        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = issuer,
            ValidateAudience = true,
            ValidAudience = audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = OrderAuth.EmailClaim,
            RoleClaimType = "role"
        };
    });

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(OrderAuth.ReadPolicy, policy => policy.RequireAuthenticatedUser())
    .AddPolicy(OrderAuth.WritePolicy, policy => policy
        .RequireAuthenticatedUser()
        .RequireAssertion(context =>
            context.User.IsInRole(OrderAuth.CustomerRole) || context.User.IsInRole(OrderAuth.AdminRole)))
    .AddPolicy(OrderAuth.AdminPolicy, policy => policy
        .RequireAuthenticatedUser()
        .RequireRole(OrderAuth.AdminRole));

builder.Services.AddOrderRateLimiting();

builder.Services.AddHealthChecks()
    .AddDbContextCheck<OrdersDbContext>("orders-db");

var app = builder.Build();

if (!app.Environment.IsEnvironment("Testing") &&
    builder.Configuration.GetValue("Database:ApplyMigrationsOnStartup", true))
{
    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<OrdersDbContext>();
    await db.Database.MigrateAsync();
}

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapOrdersEndpoints();
app.MapHealthChecks("/health").AllowAnonymous();
app.Run();

public partial class Program { }