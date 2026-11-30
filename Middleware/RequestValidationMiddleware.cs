using System.Text;
using System.Text.Json;
using Apigatwey.Models;

namespace Apigatwey.Middleware;

public class RequestValidationMiddleware
{
    private readonly RequestDelegate _next;

    public RequestValidationMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        // Solo validamos métodos de escritura que usualmente llevan Body.
        // Los uploads multipart (archivos) no son JSON y no deben bufferizarse aquí.
        var isMultipart = context.Request.ContentType?.Contains("multipart/form-data", StringComparison.OrdinalIgnoreCase) == true;
        // El hub de SignalR del chat negocia con un POST vacío y, sin WebSockets, usa
        // long polling con cuerpos que no son JSON; se reenvía tal cual al core.
        var isSignalR = context.Request.Path.StartsWithSegments("/api/chat/hub")
            || context.Request.Path.StartsWithSegments("/api/notificaciones/hub");

        if (!isMultipart && !isSignalR && (context.Request.Method == HttpMethods.Post || context.Request.Method == HttpMethods.Put))
        {
            context.Request.EnableBuffering();

            using var reader = new StreamReader(context.Request.Body, Encoding.UTF8, leaveOpen: true);
            var body = await reader.ReadToEndAsync();
            context.Request.Body.Position = 0;

            if (string.IsNullOrWhiteSpace(body))
            {
                await ReturnError(context, 400, "El cuerpo de la petición no puede estar vacío.");
                return;
            }

            try
            {
                // Intento de parseo básico para asegurar que sea un JSON válido
                using var jsonDoc = JsonDocument.Parse(body);
            }
            catch (JsonException)
            {
                await ReturnError(context, 400, "El formato de la petición no es un JSON válido.");
                return;
            }
        }

        await _next(context);
    }

    private static async Task ReturnError(HttpContext context, int statusCode, string message)
    {
        context.Response.ContentType = "application/json";
        context.Response.StatusCode = statusCode;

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
