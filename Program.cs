using Apigatwey.Middleware;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

// Permitir uploads de material (multipart) de hasta 200 MB; el default de Kestrel es 30 MB
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 209_715_200);

// ====================================================================
// SECURITY (JWT Authentication & Authorization)
// ====================================================================
var jwtSecretKey = builder.Configuration["Jwt:SecretKey"]
    ?? throw new InvalidOperationException("Jwt:SecretKey not configured.");
var keyBytes = Encoding.UTF8.GetBytes(jwtSecretKey);

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.RequireHttpsMetadata = false; // Ajustar en prod
        options.SaveToken = true;
        
        // El front-end podría enviar el JWT en una cookie ("jwt") o como Bearer header.
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                if (context.Request.Cookies.ContainsKey("jwt"))
                {
                    context.Token = context.Request.Cookies["jwt"];
                }
                return Task.CompletedTask;
            }
        };

        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(keyBytes),
            ValidateIssuer = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidateAudience = true,
            ValidAudience = builder.Configuration["Jwt:Audience"],
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("RequireJwt", policy => policy.RequireAuthenticatedUser());
});

// ====================================================================
// REVERSE PROXY (YARP)
// ====================================================================
// La ruta incluye REST, negociación de SignalR y WebSockets. La autorización
// reside en el controlador y el hub, que aceptan Bearer y access_token.
var chatRoute = builder.Configuration.GetSection("ReverseProxy:Routes:saev3-chat");
chatRoute["ClusterId"] ??= "saev3-cluster";
chatRoute["Match:Path"] ??= "/api/chat/{**catch-all}";
chatRoute["RateLimiterPolicy"] ??= "fixed";

foreach (var (name, path) in new[] {
    ("saev3-notificaciones", "/api/notificaciones/{**catch-all}"),
    ("saev3-retroalimentaciones", "/api/retroalimentaciones/{**catch-all}")
})
{
    var route = builder.Configuration.GetSection($"ReverseProxy:Routes:{name}");
    route["ClusterId"] ??= "saev3-cluster";
    route["Match:Path"] ??= path;
    route["RateLimiterPolicy"] ??= "fixed";
}

builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

// ====================================================================
// RATE LIMITING (GW_429)
// ====================================================================
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    
    // Global limiter (fallback)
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

    // Specific Policy assigned in appsettings.json
    options.AddFixedWindowLimiter("fixed", limiterOptions =>
    {
        limiterOptions.AutoReplenishment = true;
        limiterOptions.PermitLimit = 100;
        limiterOptions.QueueLimit = 0;
        limiterOptions.Window = TimeSpan.FromMinutes(1);
    });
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

// Rate limiting va antes del routing final pero YARP lo maneja por endpoint
app.UseRateLimiter();

app.UseAuthentication();
app.UseAuthorization();

// Mapear rutas del Reverse Proxy
app.MapReverseProxy();

app.Run();
