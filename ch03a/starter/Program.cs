using System.Text.Json;
using System.Text.Json.Serialization;
using EduHub.Api.Data;
using EduHub.Api.Domain;
using EduHub.Api.Middleware;
using EduHub.Api.Services;
using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// TODO(ch3a-T1): AddControllers and make enums travel as camelCase strings
//   (JsonStringEnumConverter with JsonNamingPolicy.CamelCase), so a status looks like "pending".
// TODO(ch3a-T1): AddProblemDetails() and AddOpenApi(); optional: AddRouting(o => o.LowercaseUrls = true).
// TODO(ch3a-T1): AddDbContext<AppDbContext> with UseNpgsql(builder.Configuration.GetConnectionString("Default")).
// TODO(ch3a-T1): register DI services: IClock -> SystemClock (Singleton);
//   ICourseRepository -> CourseRepository, ICourseService, IMemberService, IRegistrationService (Scoped).



// Controllers; enums travel as camelCase strings ("pending") instead of numbers.
builder.Services.AddControllers().AddJsonOptions(o =>
    o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));

// Problem Details (RFC 9457) for 400 validation errors, 500 and empty 404/405 responses.
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddRouting(o => o.LowercaseUrls = true);

builder.Services.AddDbContext<AppDbContext>(opt =>
    opt.UseNpgsql(builder.Configuration.GetConnectionString("Default")));

builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddScoped<ICourseRepository, CourseRepository>();
builder.Services.AddScoped<ICourseService, CourseService>();
builder.Services.AddScoped<IMemberService, MemberService>();
builder.Services.AddScoped<IRegistrationService, RegistrationService>();

var app = builder.Build();

// TODO(ch3a-T1): in Development only: MapOpenApi() and MapScalarApiReference().
// TODO(ch3a-T1): in Development and when !EF.IsDesignTime: create a scope, get AppDbContext,
//   await db.Database.MigrateAsync() and await DbSeeder.SeedAsync(db).
//   (EF.IsDesignTime keeps "dotnet ef migrations add" from running the seeder.)
//   Write this block now but keep it commented out until T3 is done: without tables the seeder fails at start-up.
// TODO(ch3a-T1): pipeline: UseExceptionHandler, UseStatusCodePages, UseMiddleware<RequestTimingMiddleware>, MapControllers.

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

// Development convenience: create or update the database, then add sample data.
// Skipped while "dotnet ef" runs this file at design time.
if (app.Environment.IsDevelopment() && !EF.IsDesignTime)
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
    await DbSeeder.SeedAsync(db);
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseMiddleware<RequestTimingMiddleware>();
app.MapControllers();
app.Run();
