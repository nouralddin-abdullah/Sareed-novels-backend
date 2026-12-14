using System.Text;
using System.Threading.RateLimiting;
using Infrastructure.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Sareed_novels_backend.Middlewares;
using Serilog;

namespace Sareed_novels_backend.Extensions;

public static class WebApplicationBuilderExtensions
{
    /// <summary>The rate limiter's 429 message (code <see cref="ErrorHandlingMiddleware.TooManyRequests"/>).</summary>
    public const string TooManyRequestsMessage = "طلبات كثيرة خلال وقت قصير. حاول مرة أخرى بعد بضع دقائق.";

    public static void AddPresentation(this WebApplicationBuilder builder)
    {
        // Most of what the API sends is JSON (the sitemap alone is about 190 KB) and the host doesn't compress it. Over
        // HTTPS this is safe here: BREACH needs a secret the browser attaches by itself (a cookie), and the API's only
        // credential is a bearer token the apps send themselves.
        builder.Services.AddResponseCompression(options =>
        {
            options.EnableForHttps = true;
            options.Providers.Add<BrotliCompressionProvider>();
            options.Providers.Add<GzipCompressionProvider>();
        });

        builder.Services.AddCors(options =>
        {
            // Main policy for authenticated requests (frontend with credentials)
            options.AddPolicy("AllowFrontend", policy =>
            {
                policy.WithOrigins(
                        // Development
                        "http://localhost:5173",
                        "https://localhost:5173",
                        "http://localhost:4173",
                        "https://localhost:4173",
                        // Production
                        "https://www.sardnovels.com",
                        "https://sardnovels.com",
                        // Cloudflare Pages preview/staging
                        "https://sard-frontend.pages.dev"
                    )
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .AllowCredentials();
            });

            // Policy for Expo Go and mobile testing (TODO: Remove after mobile testing)
            options.AddPolicy("AllowMobile", policy =>
            {
                policy.SetIsOriginAllowed(origin =>
                {
                    // Allow localhost with any port (for Expo Metro bundler)
                    if (origin.StartsWith("http://localhost:") || origin.StartsWith("https://localhost:"))
                        return true;

                    // Allow Expo Go (exp:// protocol)
                    if (origin.StartsWith("exp://"))
                        return true;

                    // Allow local network IPs (for Expo Go on physical devices)
                    if (origin.StartsWith("http://192.168.") || 
                        origin.StartsWith("http://10.") || 
                        origin.StartsWith("http://172."))
                        return true;

                    return false;
                })
                .AllowAnyHeader()
                .AllowAnyMethod()
                .AllowCredentials();
            });

            // Separate policy for SEO bots and pre-rendering (read-only, no credentials)
            options.AddPolicy("AllowSEO", policy =>
            {
                policy.AllowAnyOrigin()  // Allow all origins for GET requests
                    .WithMethods("GET", "HEAD", "OPTIONS")  // Read-only methods
                    .AllowAnyHeader();
            });
        });

        // 1. Configure Authentication & JWT Bearer Validation
        builder.Services.AddAuthentication(options =>
        {
            options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
            options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
        })
        .AddJwtBearer(options =>
        {
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                ValidIssuer = builder.Configuration["Jwt:Issuer"],
                ValidAudience = builder.Configuration["Jwt:Audience"],
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(builder.Configuration["Jwt:Key"]!))
            };
            // Tokens issued before their user's sign-out-everywhere cut-off are refused (ITokenRevocationService).
            options.Events = new JwtBearerEvents { OnTokenValidated = AccessTokens.RejectRevokedAsync };
        });

        // Per-client-IP limits on the anonymous account endpoints (password guessing, sign-up spam, email bombing).
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, cancellationToken) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();
                }
                // The error middleware's shape: {code, message}.
                await context.HttpContext.Response.WriteAsJsonAsync(
                    new { code = ErrorHandlingMiddleware.TooManyRequests, message = TooManyRequestsMessage }, cancellationToken);
            };
            options.AddPolicy(RateLimitPolicies.Auth, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
            options.AddPolicy(RateLimitPolicies.Email, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(15), QueueLimit = 0 }));
            // Registering and unregistering push devices (unregistering works signed out, by the token alone). Per IP
            // (this runs before authentication), and loose enough for many phones behind one carrier NAT.
            options.AddPolicy(RateLimitPolicies.Devices, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
            // Per IP, like the others; the report handler also limits each account (CreateReportCommandHandler.PerUserLimit).
            options.AddPolicy(RateLimitPolicies.Reports, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(10), QueueLimit = 0 }));
            // Checking a user name while the member types it (#69). Handles are public anyway, so the limit is light: per
            // IP (this runs before authentication), loose enough for typing with a debounce and a few members behind one
            // carrier NAT.
            options.AddPolicy(RateLimitPolicies.UserNameCheck, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 60, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
            // Uploads the server decodes and re-encodes (chapter pictures, #86): each takes the one-image-at-a-time
            // processing slot and stores a file. Per IP (this runs before authentication); 30 in 10 minutes is a chapter
            // with many pictures, with room for a few writers behind one carrier NAT.
            options.AddPolicy(RateLimitPolicies.Uploads, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(10), QueueLimit = 0 }));
        });

        // 2. Add MVC Controllers
        builder.Services.AddControllers();

        // A refused request body (the validators' Arabic messages) keeps ASP.NET's validation problem shape, with
        // {code, message} added like every other error: code ValidationFailed, message the first of the errors.
        builder.Services.Configure<ApiBehaviorOptions>(options =>
            options.InvalidModelStateResponseFactory = ValidationProblems.Respond);

        // 3. Configure Swagger/OpenAPI
        builder.Services.AddEndpointsApiExplorer();

        builder.Services.AddSwaggerGen(c =>
        {
            // Define the "Bearer" security scheme
            c.AddSecurityDefinition("bearerAuth", new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "Bearer"
            });

            // Make Swagger UI use the Bearer token
            c.AddSecurityRequirement(new OpenApiSecurityRequirement
            {
                {
                    new OpenApiSecurityScheme
                    {
                        Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "bearerAuth" }
                    },
                    new List<string>()
                }
            });
        });

        // 4. Register Custom Middlewares
        builder.Services.AddScoped<ErrorHandlingMiddleware>();
        builder.Services.AddScoped<ExecutedTimeMiddleware>();

        // 5. Configure Serilog
        builder.Host.UseSerilog((context, configuration) =>
        {
            configuration.ReadFrom.Configuration(context.Configuration);
        });
    }
}

public static class RateLimitPolicies
{
    /// <summary>Sign-in, sign-up and token endpoints: 10 requests per minute per IP.</summary>
    public const string Auth = "auth";

    /// <summary>Endpoints that send an email: 5 requests per 15 minutes per IP.</summary>
    public const string Email = "email";

    /// <summary>Push device registration and unregistration (together): 30 requests per minute per IP.</summary>
    public const string Devices = "devices";

    /// <summary>Reporting content or users: 30 requests per 10 minutes per IP (and 20 new reports an hour per account).</summary>
    public const string Reports = "reports";

    /// <summary>Checking whether a user name is free (GET /api/User/username-available): 60 requests per minute per IP.</summary>
    public const string UserNameCheck = "username-check";

    /// <summary>
    /// Picture uploads the server processes: 30 requests per 10 minutes per IP. On chapter pictures
    /// (POST /api/novel/{novelId}/chapter-images, #86); covers, posts and profile pictures have no limit yet.
    /// </summary>
    public const string Uploads = "uploads";
}
