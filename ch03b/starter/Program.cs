using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using EduHub.Api.Caching;
using EduHub.Api.Data;
using EduHub.Api.Diagnostics;
using EduHub.Api.Domain;
using EduHub.Api.FakeWeather;
using EduHub.Api.Middleware;
using EduHub.Api.Security;
using EduHub.Api.Services;
using EduHub.Api.Weather;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.IdentityModel.Tokens;
using Polly;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);
var cfg = builder.Configuration;

// Controllers; enums travel as camelCase strings ("pending") instead of numbers.
builder.Services.AddControllers().AddJsonOptions(o =>
    o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));

// Problem Details (RFC 9457) for 400 validation errors, 401/403/404 status pages and 500.
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddRouting(o => o.LowercaseUrls = true);   // Location: /api/courses/7, not /api/Courses/7

// Database. The interceptor counts SQL commands so that smoke.sh can prove a cache hit runs no SQL.
builder.Services.AddSingleton<SqlCommandCounter>();
builder.Services.AddDbContext<AppDbContext>((sp, opt) => opt
    .UseNpgsql(cfg.GetConnectionString("Default"))
    .AddInterceptors(sp.GetRequiredService<SqlCommandCounter>()));

builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddScoped<ICourseRepository, CourseRepository>();
builder.Services.AddScoped<ICourseService, CourseService>();
builder.Services.AddScoped<IMemberService, MemberService>();
builder.Services.AddScoped<IRegistrationService, RegistrationService>();

// ---- ch3b-T1 / T2: caching -------------------------------------------------------------------
builder.Services.AddMemoryCache();                                        // IMemoryCache in the app's RAM (given)
builder.Services.AddSingleton<ICourseCache, CourseCache>();               // singleton: it only uses singleton caches (given)
// TODO(ch3b-T2): replace the in-process placeholder below with Redis:
//   builder.Services.AddStackExchangeRedisCache(o => { o.Configuration = cfg["Redis:ConnectionString"]; o.InstanceName = "eduhub:"; });
//   (docker compose up -d starts Redis on localhost:6379; the package is already in the .csproj)
builder.Services.AddStackExchangeRedisCache(o =>
{
    o.Configuration = cfg["Redis:ConnectionString"];
    o.InstanceName = "eduhub:";
});

// ---- ch3b-T3: Output Caching -----------------------------------------------------------------
// TODO(ch3b-T3): builder.Services.AddOutputCache(...) with a policy named CachePolicies.Catalog:
//   Expire(60 seconds), Tag(CachePolicies.CoursesTag), SetVaryByHeader("Origin"). Then app.UseOutputCache() below.
builder.Services.AddOutputCache(o => o.AddPolicy(CachePolicies.Catalog, b => b
    .Expire(TimeSpan.FromSeconds(60))
    .Tag(CachePolicies.CoursesTag)
    .SetVaryByHeader("Origin")));

// ---- ch3b-T4: typed HttpClient + resilience --------------------------------------------------
// TODO(ch3b-T4): builder.Services.AddHttpClient<WeatherClient>(client => { BaseAddress = new Uri(cfg["Weather:BaseUrl"]!); UserAgent "EduHub/1.0" })
//   .AddStandardResilienceHandler(o => { ... }) and set, from the "Weather" section of appsettings:
//     AttemptTimeout   <- AttemptTimeoutSeconds        TotalRequestTimeout <- TotalTimeoutSeconds
//     Retry.MaxRetryAttempts <- MaxRetryAttempts       Retry.Delay <- RetryDelayMs (Exponential backoff, UseJitter = true)
//     Retry.DisableForUnsafeHttpMethods()
//     CircuitBreaker.FailureRatio = 0.5, MinimumThroughput <- CircuitMinimumThroughput,
//     SamplingDuration <- CircuitSamplingSeconds, BreakDuration <- CircuitBreakSeconds
//   (usings: Microsoft.Extensions.Http.Resilience, Polly)
builder.Services.AddHttpClient<WeatherClient>(client =>
    {
        client.BaseAddress = new Uri(cfg["Weather:BaseUrl"]!);
        client.DefaultRequestHeaders.UserAgent.ParseAdd("EduHub/1.0");
    })
    .AddStandardResilienceHandler(o =>
    {
        o.AttemptTimeout.Timeout = TimeSpan.FromSeconds(cfg.GetValue("Weather:AttemptTimeoutSeconds", 5));
        o.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(cfg.GetValue("Weather:TotalTimeoutSeconds", 20));
        o.Retry.MaxRetryAttempts = cfg.GetValue("Weather:MaxRetryAttempts", 3);
        o.Retry.Delay = TimeSpan.FromMilliseconds(cfg.GetValue("Weather:RetryDelayMs", 1000));
        o.Retry.BackoffType = DelayBackoffType.Exponential;
        o.Retry.UseJitter = true;
        o.Retry.DisableForUnsafeHttpMethods();
        o.CircuitBreaker.FailureRatio = 0.5;
        o.CircuitBreaker.MinimumThroughput = cfg.GetValue("Weather:CircuitMinimumThroughput", 10);
        o.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(cfg.GetValue("Weather:CircuitSamplingSeconds", 30));
        o.CircuitBreaker.BreakDuration = TimeSpan.FromSeconds(cfg.GetValue("Weather:CircuitBreakSeconds", 5));
    });
if (builder.Environment.IsDevelopment())
    builder.Services.AddSingleton<FakeWeatherState>();         // local stand-in for the weather API (given)

// ---- ch3b-T5: Identity + JWT -----------------------------------------------------------------
// TODO(ch3b-T5): builder.Services.AddIdentityCore<ApplicationUser>(o => { Password.RequiredLength = 8; User.RequireUniqueEmail = true;
//   Lockout.MaxFailedAccessAttempts = 5; }).AddRoles<IdentityRole>().AddEntityFrameworkStores<AppDbContext>();
builder.Services.AddIdentityCore<ApplicationUser>(o =>
    {
        o.Password.RequiredLength = 8;
        o.User.RequireUniqueEmail = true;
        o.Lockout.MaxFailedAccessAttempts = 5;
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<AppDbContext>();
// TODO(ch3b-T5): builder.Services.AddScoped<ITokenService, TokenService>();
builder.Services.AddScoped<ITokenService, TokenService>();
// TODO(ch3b-T5): read Jwt:SecretKey (fail at start-up if it is missing and !EF.IsDesignTime), then
//   builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o => o.TokenValidationParameters = new TokenValidationParameters
//   { ValidateIssuer, ValidIssuer, ValidateAudience, ValidAudience, ValidateLifetime = true, ValidateIssuerSigningKey = true,
//     IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret)), ClockSkew = TimeSpan.FromMinutes(1) });
var jwtSecret = cfg["Jwt:SecretKey"];
if (string.IsNullOrWhiteSpace(jwtSecret) && !EF.IsDesignTime)
    throw new InvalidOperationException(
        "Jwt:SecretKey is missing. Set it with user-secrets or the environment variable Jwt__SecretKey (at least 32 characters).");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o => o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,   ValidIssuer = cfg["Jwt:Issuer"],
        ValidateAudience = true, ValidAudience = cfg["Jwt:Audience"],
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret ?? new string('x', 32))),
        ClockSkew = TimeSpan.FromMinutes(1),
    });
// TODO(ch3b-T5): builder.Services.AddAuthorization();   // needed by [Authorize] on GET /api/auth/me (T6 adds the named policies)
builder.Services.AddAuthorization();

// ---- ch3b-T6: authorization policies + CORS (needs T5) ----------------------------------
// TODO(ch3b-T6): builder.Services.AddAuthorizationBuilder()
//   .AddPolicy(AuthPolicies.AdminOnly, p => p.RequireRole(IdentitySeeder.AdminRole))
//   .AddPolicy(AuthPolicies.CanDeleteCourses, p => p.RequireClaim(IdentitySeeder.PermissionClaim, IdentitySeeder.CoursesDeletePermission));
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(AuthPolicies.AdminOnly, p => p.RequireRole(IdentitySeeder.AdminRole))
    .AddPolicy(AuthPolicies.CanDeleteCourses, p =>
        p.RequireClaim(IdentitySeeder.PermissionClaim, IdentitySeeder.CoursesDeletePermission));
// TODO(ch3b-T6): builder.Services.AddCors(o => o.AddPolicy(AuthPolicies.CorsFrontend, p => p.WithOrigins(<Cors:AllowedOrigins from appsettings>)
//   .AllowAnyHeader().AllowAnyMethod())). Exact origins only (the IN4529 front-end runs on http://localhost:5173): never AllowAnyOrigin.
builder.Services.AddCors(o => o.AddPolicy(AuthPolicies.CorsFrontend, p => p
    .WithOrigins(cfg.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [])
    .AllowAnyHeader()
    .AllowAnyMethod()));

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();                 // /openapi/v1.json
    app.MapScalarApiReference();      // /scalar/v1
    app.MapDiagnostics();             // /api/diagnostics/cache (used by scripts/smoke.sh)
    app.MapFakeWeather();             // /fake-weather/... (local stand-in for Open-Meteo)
}

// Development convenience: create or update the database, then add sample data.
// Skipped while "dotnet ef" runs this file at design time; production applies migrations as a separate step.
if (app.Environment.IsDevelopment() && !EF.IsDesignTime)
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
    await DbSeeder.SeedAsync(db);
    // TODO(ch3b-T5): after Identity is registered, add: await IdentitySeeder.SeedAsync(scope.ServiceProvider, cfg);
    //   (creates the roles Admin and Member and the sample administrator from Seed:Admin in appsettings.Development.json)
    await IdentitySeeder.SeedAsync(scope.ServiceProvider, cfg);
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseMiddleware<RequestTimingMiddleware>();
// TODO(ch3b-T6): app.UseCors(AuthPolicies.CorsFrontend);   // first, so even a 401 carries the CORS headers
app.UseCors(AuthPolicies.CorsFrontend);
// TODO(ch3b-T5): app.UseAuthentication();                  // "who are you?"
app.UseAuthentication();
// TODO(ch3b-T5): app.UseAuthorization();                   // "what may you do?"  (always after UseAuthentication)
app.UseAuthorization();
// TODO(ch3b-T3): app.UseOutputCache();                     // after CORS and authorization
app.UseOutputCache();
app.MapControllers();
app.Run();
