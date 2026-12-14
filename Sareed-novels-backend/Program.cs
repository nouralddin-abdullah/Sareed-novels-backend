using Application.Extensions;
using Domain.Entities;
using Infrastructure.Extensions;
using Infrastructure.Persistence;
using Infrastructure.Seed;
using Microsoft.EntityFrameworkCore;
using Sareed_novels_backend.Extensions;
using Sareed_novels_backend.Middlewares;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

//Add Services Extensions
builder.Services.AddInfrastructure(builder.Configuration, builder.Environment.IsDevelopment());
builder.AddPresentation();
builder.Services.AddApplication();
var app = builder.Build();

// Apply pending migrations on startup (Production)
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    try
    {
        var dbContext = services.GetRequiredService<ApplicationDbContext>();
        var logger = services.GetRequiredService<ILogger<Program>>();
        
        logger.LogInformation("Checking for pending migrations...");
        var pendingMigrations = await dbContext.Database.GetPendingMigrationsAsync();
        
        if (pendingMigrations.Any())
        {
            logger.LogInformation("Applying {Count} pending migrations: {Migrations}", 
                pendingMigrations.Count(), 
                string.Join(", ", pendingMigrations));
            
            await dbContext.Database.MigrateAsync();
            logger.LogInformation("Migrations applied successfully");
        }
        else
        {
            logger.LogInformation("No pending migrations");
        }
        
        // Seed roles after migrations
        await RoleSeeder.SeedRolesAsync(services);
        
        // Seed genres after migrations
        var genreLogger = services.GetRequiredService<ILogger<GenreSeeder>>();
        var genreSeeder = new GenreSeeder(dbContext, genreLogger);
        await genreSeeder.SeedAsync();

        // Fill normalized search columns for rows that predate them (no-op once done)
        var backfilled = await dbContext.BackfillSearchColumnsAsync();
        if (backfilled > 0)
        {
            logger.LogInformation("Backfilled search columns for {Count} rows", backfilled);
        }
    }
    catch (Exception ex)
    {
        var logger = services.GetRequiredService<ILogger<Program>>();
        logger.LogError(ex, "An error occurred while applying migrations, seeding roles, or seeding genres");
        throw; // Stop startup if migrations fail
    }
}

// First, so every response (errors included) leaves compressed when the client accepts it.
app.UseResponseCompression();

// Request logging goes outside the error handler so it records the status the client actually gets:
// inside it, every handled 403/404/429 (a wrong password, a missing novel) was logged as an ERR 500 with a stack trace.
app.UseSerilogRequestLogging();
app.UseMiddleware<ErrorHandlingMiddleware>();
app.UseMiddleware<ExecutedTimeMiddleware>();
// Configure the HTTP request pipeline.
//if (app.Environment.IsDevelopment())
//{
    
//}
app.UseSwagger();
app.UseSwaggerUI();

app.UseHttpsRedirection();

// Apply CORS conditionally based on request method
app.Use(async (context, next) =>
{
    // Use permissive policy for read-only requests (SEO bots, pre-rendering)
    if (context.Request.Method == "GET" || context.Request.Method == "HEAD")
    {
        var corsService = context.RequestServices.GetRequiredService<Microsoft.AspNetCore.Cors.Infrastructure.ICorsService>();
        var corsPolicyProvider = context.RequestServices.GetRequiredService<Microsoft.AspNetCore.Cors.Infrastructure.ICorsPolicyProvider>();
        var policy = await corsPolicyProvider.GetPolicyAsync(context, "AllowSEO");
        if (policy != null)
        {
            var corsResult = corsService.EvaluatePolicy(context, policy);
            corsService.ApplyResult(corsResult, context.Response);
        }
    }
    await next();
});

app.UseCors("AllowFrontend");  // Web frontend

// After CORS, so a 429 still carries the CORS headers and the web app can read it.
app.UseRateLimiter();

app.UseAuthentication();

app.UseAuthorization();

app.MapControllers();

app.Run();
