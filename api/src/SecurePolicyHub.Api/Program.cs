using System.Globalization;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Scalar.AspNetCore;
using SecurePolicyHub.Api;
using SecurePolicyHub.Api.Middleware;
using SecurePolicyHub.Api.Security;
using SecurePolicyHub.Application;
using SecurePolicyHub.Infrastructure;
using SecurePolicyHub.Infrastructure.Identity;

// Numbers and dates look the same on every server, whatever its language settings.
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(kestrel =>
{
    kestrel.AddServerHeader = false;
    kestrel.Limits.MaxRequestBodySize = 1024 * 1024;
});

builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(console => console.IncludeScopes = true);

builder.Services.AddInfrastructure();
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<IRequestContext, HttpRequestContext>();
builder.Services.AddControllers(options => options.AllowEmptyInputInBodyModelBinding = false)
    .AddJsonOptions(options =>
    {
        // A field the endpoint does not know, such as "role" on registration, is an error.
        options.JsonSerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
        options.JsonSerializerOptions.NumberHandling = JsonNumberHandling.Strict;
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
        options.AllowInputFormatterExceptionMessages = false;
    });

// The OpenAPI document describes numbers and enums according to these options, not the controllers' own.
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
});

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
builder.Services.ConfigureOptions<JwtBearerSetup>();
builder.Services.AddAuthorization(AccessPolicies.Configure);
builder.Services.AddSingleton<IAuthorizationHandler, PolicyAccessHandler>();
builder.Services.AddSingleton<IAuthorizationHandler, ClaimAccessHandler>();
builder.Services.AddSingleton<IAuthorizationHandler, SecondFactorHandler>();
builder.Services.AddSingleton<IAuthorizationMiddlewareResultHandler, SecondFactorAnswer>();
builder.Services.AddSingleton(provider =>
    provider.GetRequiredService<IConfiguration>().GetSection("RateLimits").Get<RateLimitSettings>() ?? new RateLimitSettings());
builder.Services.AddRateLimiter(RateLimits.Configure);

builder.Services.AddOpenApi("v1", options => options
    .AddDocumentTransformer<BearerTokenDocumentation>()
    .AddOperationTransformer<BearerTokenDocumentation>());
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: ["ready"]);

builder.Services.AddExceptionHandler<DomainErrorHandler>();
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
    context.ProblemDetails.Extensions["correlationId"] = context.HttpContext.TraceIdentifier);

builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
    .WithOrigins(builder.Configuration.AllowedOrigins())
    .WithMethods("GET", "POST", "PUT")
    .WithHeaders("Authorization", "Content-Type", "Idempotency-Key")
    .AllowCredentials()));

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;

    // Only a proxy we run may tell us the client's address. Otherwise anyone could fake it.
    if (builder.Configuration["Proxy:TrustedNetwork"] is { Length: > 0 } network)
    {
        options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
    }
});

var app = builder.Build();

// Fail at startup rather than at the first request if the key is missing or unusable. The build
// also starts this program, to write the OpenAPI document, and has no key.
if (System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name != "GetDocument.Insider")
{
    app.Services.GetRequiredService<JwtSigningKey>();
    app.Services.GetRequiredService<MfaSecretProtector>();
}

// Order matters: each request passes through these from top to bottom.
app.UseForwardedHeaders();
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseExceptionHandler();
app.UseStatusCodePages();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseCors();
app.UseAuthentication();

// After authentication, so that signed-in callers are counted per user instead of per address.
app.UseRateLimiter();
app.UseMiddleware<DeniedAccessMiddleware>();
app.UseAuthorization();

app.MapControllers();
app.MapHealthChecks("/health/live", new() { Predicate = _ => false }).AllowAnonymous().DisableRateLimiting();
app.MapHealthChecks("/health/ready", new() { Predicate = check => check.Tags.Contains("ready") })
    .AllowAnonymous().DisableRateLimiting();

// Without this, an unknown address would answer 401, because the fallback policy covers it too.
app.MapFallback("{*path}", () => Results.NotFound()).AllowAnonymous();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.MapScalarApiReference().AllowAnonymous();
}

app.Run();
