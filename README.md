# Apigatwey

API Gateway inteligente para arquitectura de microservicios, construido con **ASP.NET Core** y **YARP (Yet Another Reverse Proxy)**.

---

## Arquitectura

```
                    ┌─────────────┐
                    │   Cliente   │
                    │  (Angular)  │
                    └──────┬──────┘
                           │
                           ▼
                    ┌─────────────┐
                    │  Apigatwey  │
                    │  (Gateway)  │
                    │ :5190       │
                    └──────┬──────┘
                           │
              ┌────────────┼────────────┐
              ▼            ▼            ▼
     ┌────────────┐ ┌────────────┐ ┌────────────┐
     │  Identity   │ │  Student   │ │  Clinical  │
     │ :5137       │ │ :5112      │ │ :5005      │
     └────────────┘ └────────────┘ └────────────┘
         Auth          Alumnos        TEA
         Usuarios      Inscripciones  CIE
         Catálogos     Materiales     Reportes
         Roles         Asignaciones   Canalizaciones
                       Seguimientos
```

## Componentes

### 1. Reverse Proxy (YARP)

Enruta peticiones entrantes a los microservicios correspondientes según el patrón de la ruta `/api/{segmento}/...`.

| Ruta | Segmentos | Destino | Puerto |
|------|-----------|---------|--------|
| `identity-route` | auth, usuarios, catalogos, roles | `identity-cluster` | `5137` |
| `student-route` | alumnos, inscripciones, materiales, asignaciones, seguimientos | `student-cluster` | `5112` |
| `clinical-route` | tea, cie, reportes, canalizaciones | `clinical-cluster` | `5005` |

### 2. Middleware de Validación (`GW_400`)

- **`RequestValidationMiddleware`** — Valida que las peticiones `POST` y `PUT` contengan un cuerpo JSON válido.
- Si el cuerpo está vacío o no es JSON, retorna un error estandarizado `GW_400`.

### 3. Middleware de Respuestas del Gateway (`GW_404`, `GW_429`, `GW_502`, `GW_503`, `GW_504`)

- **`GatewayResponseMiddleware`** — Intercepta respuestas de error del gateway y las envuelve en un formato JSON uniforme.
- Códigos manejados:
  - `GW_404` — Ruta no encontrada
  - `GW_429` — Demasiadas peticiones (Rate Limiting)
  - `GW_502` — Microservicio no responde (Bad Gateway)
  - `GW_503` — Servicio no disponible
  - `GW_504` — Timeout del microservicio

### 4. Rate Limiting

Límite global de **100 peticiones por minuto** por dirección IP, con respuesta `429 Too Many Requests`.

### 5. CORS

Política `AllowAngularDev` configurada para el frontend en `http://localhost:4200`.

## Formato de Respuesta

Todas las respuestas del gateway siguen el esquema **`ApiResponse<T>`**:

```json
{
  "statusCode": 400,
  "intOpCode": "GW_400",
  "data": "El cuerpo de la petición no puede estar vacío."
}
```

| Campo | Tipo | Descripción |
|-------|------|-------------|
| `statusCode` | `int` | Código HTTP estándar |
| `intOpCode` | `string` | Código interno del Gateway (`GW_{statusCode}`) |
| `data` | `T` | Payload de datos o mensaje de error |

## Requisitos

- [.NET SDK 10.0](https://dotnet.microsoft.com/download/dotnet/10.0) o superior
- Los microservicios destino deben estar corriendo en los puertos configurados

## Configuración

Toda la configuración sensible (rutas de microservicios, destinos, etc.) se define en `appsettings.json`:

```json
{
  "ReverseProxy": {
    "Routes": { ... },
    "Clusters": { ... }
  }
}
```

> **Importante:** `appsettings.json` está en `.gitignore` por contener URLs internas. Desplegar con **User Secrets** o variables de entorno en producción.

### Variables de entorno
| Variable | Descripción |
|----------|-------------|
| `ASPNETCORE_ENVIRONMENT` | `Development` / `Production` |
| `Kestrel__Endpoints__Http__Url` | Puerto del gateway (ej: `http://*:5190`) |

## Uso

```bash
# Restaurar dependencias
dotnet restore

# Ejecutar en desarrollo
dotnet run

# Construir para producción
dotnet publish -c Release -o ./publish
```

Por defecto corre en `http://localhost:5190`.

## Estructura del Proyecto

```
Apigatwey/
├── Middleware/
│   ├── GatewayResponseMiddleware.cs   # Envuelve errores del gateway
│   └── RequestValidationMiddleware.cs # Valida JSON en requests
├── Models/
│   └── ApiResponse.cs                 # Modelo de respuesta estándar
├── Properties/
│   └── launchSettings.json            # Perfiles de lanzamiento
├── appsettings.json                   # Configuración (rutas, clusters, etc.)
├── Program.cs                         # Punto de entrada y pipeline
├── Apigatwey.csproj                   # Proyecto .NET (net10.0)
└── Apigatwey.sln                      # Solución
```

## Dependencias

| Paquete | Versión | Propósito |
|---------|---------|-----------|
| `Yarp.ReverseProxy` | `2.3.0` | Proxy inverso y enrutamiento |

## Licencia

MIT
