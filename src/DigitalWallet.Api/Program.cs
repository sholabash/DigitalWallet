using System.Text;
using DigitalWallet.Api;
using DigitalWallet.Api.Background;
using DigitalWallet.Api.ErrorHandling;
using DigitalWallet.Api.Security;
using DigitalWallet.Application;
using DigitalWallet.Application.Abstractions;
using DigitalWallet.Application.Services;
using DigitalWallet.Infrastructure;
using DigitalWallet.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);
var configuration = builder.Configuration;

// ---------------------------------------------------------------------------
// 1. Read and check configuration (fail at startup, not on the first request)
// ---------------------------------------------------------------------------
var jwtOptions = configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
jwtOptions.Validate();

var connectionString = configuration.GetConnectionString("Default");
if (string.IsNullOrWhiteSpace(connectionString))
    throw new InvalidOperationException("Connection string 'Default' is missing.");

// ---------------------------------------------------------------------------
// 2. Register services (dependency injection)
// ---------------------------------------------------------------------------
builder.Services.AddApplication();                     // use cases
builder.Services.AddInfrastructure(connectionString);  // database, hashing, clock

builder.Services.AddSingleton(jwtOptions);
builder.Services.AddSingleton<ITokenService, JwtTokenService>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();

// Validate the JWT on every request that needs authentication.
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false; // keep "sub" as "sub" (no renaming to long XML claim names)
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtOptions.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.Key)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30) // small tolerance for clock differences between servers
        };

        // A token stays valid for up to an hour, but a suspended user must be locked out NOW.
        // After the signature checks pass, look the user up once (primary-key query) and reject
        // the request if the account was suspended since the token was issued.
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var sub = context.Principal?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
                var users = context.HttpContext.RequestServices.GetRequiredService<IUserRepository>();

                if (!Guid.TryParse(sub, out var userId) ||
                    !await users.IsActiveAsync(userId, context.HttpContext.RequestAborted))
                {
                    context.Fail("Account is suspended or no longer exists.");
                }
            }
        };
    });

// "admin" policy: the token must contain role = Admin. Used by AdminController.
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(AuthPolicies.Admin, policy => policy
        .RequireAuthenticatedUser()
        .RequireClaim(AuthPolicies.RoleClaim, "Admin"));

// Max N register/login calls per minute. Configurable so tests can raise it.
var authPermitLimit = configuration.GetValue("RateLimiting:AuthPermitLimit", 10);
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddFixedWindowLimiter(RateLimitPolicies.Auth, window =>
    {
        window.PermitLimit = authPermitLimit;
        window.Window = TimeSpan.FromMinutes(1);
        window.QueueLimit = 0;
    });
});

// CORS: browsers block a web page on one address (the Blazor app, https://localhost:7280)
// from calling an API on another (https://localhost:7180) unless the API says it's allowed.
// Only the addresses listed in configuration may call us.
var allowedOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options =>
    options.AddPolicy(CorsPolicies.WebApp, policy => policy
        .WithOrigins(allowedOrigins)
        .AllowAnyHeader()   // Authorization, Idempotency-Key, Content-Type...
        .AllowAnyMethod()));

builder.Services.AddProblemDetails();                              // standard JSON error format
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();    // exceptions -> status codes
builder.Services.AddControllers();
builder.Services.AddOpenApi();                                     // API description at /openapi/v1.json

// The job that sends scheduled transfers every minute. Switched off in tests, which
// call ScheduledTransferService.RunDueAsync directly with a chosen time instead.
if (configuration.GetValue("ScheduledTransfers:WorkerEnabled", true))
    builder.Services.AddHostedService<ScheduledTransferWorker>();

var app = builder.Build();

// ---------------------------------------------------------------------------
// 3. Create/upgrade the database schema (Development, Docker and tests only)
// ---------------------------------------------------------------------------
if (configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
}

// Promote the users listed in "Admin:Emails" (user-secrets) to Admin. See AdminBootstrapper.
var adminEmails = configuration.GetSection("Admin:Emails").Get<string[]>() ?? [];
if (adminEmails.Length > 0)
{
    using var scope = app.Services.CreateScope();
    var bootstrapper = scope.ServiceProvider.GetRequiredService<AdminBootstrapper>();
    var promoted = await bootstrapper.PromoteAsync(adminEmails, CancellationToken.None);
    if (promoted.Count > 0)
        app.Logger.LogInformation("Promoted to admin: {Emails}", string.Join(", ", promoted));
}

// Demo accounts with wallets and history for the hosted demo (Demo:Enabled = true, Demo:Password set).
if (configuration.GetValue<bool>("Demo:Enabled"))
    await DigitalWallet.Api.Demo.DemoDataSeeder.SeedAsync(app.Services, configuration, app.Logger);

// ---------------------------------------------------------------------------
// 4. HTTP pipeline - middleware runs top to bottom on every request
// ---------------------------------------------------------------------------
app.UseExceptionHandler();      // catches exceptions from everything below
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}
app.UseHttpsRedirection();
app.UseCors(CorsPolicies.WebApp); // must run before authentication
app.UseRateLimiter();
app.UseAuthentication();        // who are you? (reads the token)
app.UseAuthorization();         // are you allowed? (checks [Authorize])
app.MapControllers();

app.Run();

// Makes Program visible to the integration-test project (WebApplicationFactory<Program>).
public partial class Program { }
