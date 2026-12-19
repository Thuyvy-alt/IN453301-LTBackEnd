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
builder.Services.AddMemoryCache();                                        // T1: IMemoryCache in the app's RAM
builder.Services.AddStackExchangeRedisCache(o =>                          // T2: IDistributedCache backed by Redis
{
    o.Configuration = cfg["Redis:ConnectionString"];
    o.InstanceName = "eduhub:";                                           // key prefix, avoids clashes with other apps
});
builder.Services.AddSingleton<ICourseCache, CourseCache>();               // singleton: it only uses singleton caches

// ---- ch3b-T3: Output Caching -----------------------------------------------------------------
builder.Services.AddOutputCache(o => o.AddPolicy(CachePolicies.Catalog, b => b
    .Expire(TimeSpan.FromSeconds(60))
    .Tag(CachePolicies.CoursesTag)           // one EvictByTagAsync("courses") clears every tagged response
    .SetVaryByHeader("Origin")));            // keep per-origin CORS headers from leaking between front-ends

// ---- ch3b-T4: typed HttpClient + resilience --------------------------------------------------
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
        o.Retry.DisableForUnsafeHttpMethods();                 // never retry POST/PUT/PATCH/DELETE blindly
        o.CircuitBreaker.FailureRatio = 0.5;
        o.CircuitBreaker.MinimumThroughput = cfg.GetValue("Weather:CircuitMinimumThroughput", 10);
        o.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(cfg.GetValue("Weather:CircuitSamplingSeconds", 30));
        o.CircuitBreaker.BreakDuration = TimeSpan.FromSeconds(cfg.GetValue("Weather:CircuitBreakSeconds", 5));
    });
if (builder.Environment.IsDevelopment())
    builder.Services.AddSingleton<FakeWeatherState>();         // local stand-in for the weather API

// ---- ch3b-T5: Identity + JWT -----------------------------------------------------------------
builder.Services.AddIdentityCore<ApplicationUser>(o =>
    {
        o.Password.RequiredLength = 8;
        o.User.RequireUniqueEmail = true;
        o.Lockout.MaxFailedAccessAttempts = 5;
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<AppDbContext>();                 // AddIdentityCore: no cookies, so JWT stays the only scheme
builder.Services.AddScoped<ITokenService, TokenService>();

var jwtSecret = cfg["Jwt:SecretKey"];
if (string.IsNullOrWhiteSpace(jwtSecret) && !EF.IsDesignTime)
    throw new InvalidOperationException(
        "Jwt:SecretKey is missing. Set it with user-secrets or the environment variable Jwt__SecretKey (at least 32 characters).");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o => o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,   ValidIssuer = cfg["Jwt:Issuer"],
        ValidateAudience = true, ValidAudience = cfg["Jwt:Audience"],
        ValidateLifetime = true,                               // an expired token is rejected
        ValidateIssuerSigningKey = true,                       // a modified token is rejected
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret ?? new string('x', 32))),
        ClockSkew = TimeSpan.FromMinutes(1),                   // default is 5 minutes; tighter is safer
    });
builder.Services.AddAuthorization();                           // needed by [Authorize] on GET /api/auth/me

// ---- ch3b-T6: authorization policies + CORS --------------------------------------------------
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(AuthPolicies.AdminOnly, p => p.RequireRole(IdentitySeeder.AdminRole))
    .AddPolicy(AuthPolicies.CanDeleteCourses, p =>
        p.RequireClaim(IdentitySeeder.PermissionClaim, IdentitySeeder.CoursesDeletePermission));

builder.Services.AddCors(o => o.AddPolicy(AuthPolicies.CorsFrontend, p => p
    .WithOrigins(cfg.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [])   // exact origins, never AllowAnyOrigin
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

// Development convenience: create or update the database, then add sample data and the admin account.
// Skipped while "dotnet ef" runs this file at design time; production applies migrations as a separate step.
if (app.Environment.IsDevelopment() && !EF.IsDesignTime)
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
    await DbSeeder.SeedAsync(db);
    await IdentitySeeder.SeedAsync(scope.ServiceProvider, cfg);
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseMiddleware<RequestTimingMiddleware>();
app.UseCors(AuthPolicies.CorsFrontend);   // 1. CORS first, so even a 401 carries the CORS headers
app.UseAuthentication();                  // 2. "Who are you?"
app.UseAuthorization();                   // 3. "What may you do?"
app.UseOutputCache();                     // after CORS and authorization, as in the slides
app.MapControllers();
app.Run();
