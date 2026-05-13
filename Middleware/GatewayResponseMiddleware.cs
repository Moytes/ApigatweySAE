using System.Net;
using System.Text.Json;
using Apigatwey.Models;

namespace Apigatwey.Middleware;

public class GatewayResponseMiddleware
{
    private readonly RequestDelegate _next;

    public GatewayResponseMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        await _next(context);

        // Si la respuesta es un error originado en el Gateway (404, 502, 503, 504)
        // y el Body está vacío o no es JSON, lo envolvemos.
        if (context.Response.StatusCode >= 400 && !context.Response.HasStarted)
        {
            var statusCode = context.Response.StatusCode;
            
            // Solo intervenimos si no hay contenido o si es un error de infraestructura claro
            if (statusCode == 404 || statusCode == 429 || statusCode == 502 || statusCode == 503 || statusCode == 504)
            {
                context.Response.ContentType = "application/json";
                
                string message = statusCode switch
                {
                    404 => "Ruta no encontrada en el Gateway.",
                    429 => "Demasiadas peticiones. Por favor, intente más tarde.",
                    502 => "El microservicio no responde (Bad Gateway).",
                    503 => "Servicio temporalmente no disponible.",
                    _ => "Error de infraestructura en el Gateway."
                };

                var response = new ApiResponse<string>(
                    statusCode,
                    $"GW_{statusCode}",
                    message
                );

                var json = JsonSerializer.Serialize(response, new JsonSerializerOptions
                {
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase
                });

                await context.Response.WriteAsync(json);
            }
        }
    }
}
