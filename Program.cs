using Apigatwey.Middleware;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

// ====================================================================
// REVERSE PROXY (YARP)
// ====================================================================
builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

// ====================================================================
// RATE LIMITING (GW_429)
// ====================================================================
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
            factory: partition => new FixedWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = 100,
                QueueLimit = 0,
                Window = TimeSpan.FromMinutes(1)
            }));
});

// ====================================================================
// CORS (Para el Front-end)
// ====================================================================
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAngularDev", policy =>
    {
        policy.WithOrigins("http://localhost:4200")
            .AllowAnyMethod()
            .AllowAnyHeader()
            .AllowCredentials();
    });
});

var app = builder.Build();

// Validaciones de entrada (JSON Válido)
app.UseMiddleware<RequestValidationMiddleware>();

// Middleware para transformar respuestas del Gateway a JSchema (GW_)
app.UseMiddleware<GatewayResponseMiddleware>();

app.UseCors("AllowAngularDev");

app.UseRateLimiter();

// Mapear rutas del Reverse Proxy
app.MapReverseProxy();

app.Run();
