# Dessti Accesos (reingeniería)

Sistema de control de accesos y asistencia. Reescritura completa del sistema anterior, sin dependencia de su código ni de su base de datos.

## Stack

- .NET 10 (LTS) y ASP.NET Core, Clean Architecture
- PostgreSQL con Entity Framework Core 10 (Npgsql)
- Autenticación JWT de vida corta y refresh token rotativo en cookie HttpOnly
- Serilog, OpenAPI y Scalar (solo en desarrollo)
- Pruebas con xUnit

## Estructura

```
src/
  Dessti.Accesos.Domain          Entidades y reglas puras (sin dependencias externas)
  Dessti.Accesos.Application     Casos de uso, validaciones y puertos (interfaces)
  Dessti.Accesos.Infrastructure  EF Core, Identity, JWT, repositorios
  Dessti.Accesos.Api             Endpoints, seguridad HTTP y configuración
tests/
  Dessti.Accesos.Domain.Tests
  Dessti.Accesos.Application.Tests
```

## Requisitos

- SDK de .NET 10
- PostgreSQL 15 o superior

## Puesta en marcha (desarrollo)

1. Crea un rol y una base de datos en PostgreSQL:

   ```sql
   CREATE ROLE dessti_app LOGIN PASSWORD '<elige-una-contraseña>';
   CREATE DATABASE dessti_accesos OWNER dessti_app;
   ```

2. Guarda los secretos fuera del repositorio con user-secrets (contraseñas de 12+ caracteres con mayúscula, minúscula, número y símbolo):

   ```
   dotnet user-secrets init --project src/Dessti.Accesos.Api
   dotnet user-secrets set "ConnectionStrings:Default" "Host=localhost;Port=5432;Database=dessti_accesos;Username=dessti_app;Password=<la-contraseña>" --project src/Dessti.Accesos.Api
   dotnet user-secrets set "Seed:SuperAdminPassword" "<contraseña>" --project src/Dessti.Accesos.Api
   dotnet user-secrets set "Seed:AdminPassword" "<contraseña>" --project src/Dessti.Accesos.Api
   ```

3. Ejecuta la API. En desarrollo aplica las migraciones pendientes y, la primera vez, crea el super administrador `superadmin@dessti.local` y una empresa demo con el administrador `admin@demo.local`. Las nuevas columnas (comidas, geocerca estricta, dirección de sede, cambio de contraseña) se agregan sin borrar los datos de prueba existentes:

   ```
   dotnet run --project src/Dessti.Accesos.Api
   ```

   La documentación interactiva queda en `/scalar/v1` (solo en desarrollo).

## Pruebas

```
dotnet test
```

## Simulación previa a producción

`powershell -ExecutionPolicy Bypass -File .\scripts\simular-datos.ps1` (opciones: `-Empleados 150 -Meses 4 -Reiniciar`).

Crea una base aparte (`dessti_simulacion`, sin tocar la de trabajo) con una empresa de 100-150 empleados, horarios de oficina, matutino, mixto con sábados y nocturno, modalidad híbrida y de campo, altas y bajas a mitad del periodo, festivos, retardos, faltas e intentos fuera de geocerca. Simula meses de checadas firmadas, cierra cada día, sella la cadena de integridad y la verifica. Luego intenta modificar, borrar e insertar registros con fecha pasada dentro de transacciones que se revierten, y confirma que cada alteración se detecta. Termina con código distinto de cero si algo falla; el reporte queda en `logs\`.

Solo corre en `Development` y contra una base cuyo nombre contenga `sim`.

## Producción (IIS)

Generar el paquete: `powershell -ExecutionPolicy Bypass -File .\scripts\publish.ps1` (corre todas las pruebas y deja API + web en `artifacts\publish`). Copiar su contenido al sitio de IIS.

**Servidor**
- ASP.NET Core Hosting Bundle (versión 10) y la característica "Protocolo WebSocket" de IIS (tiempo real).
- Grupo de aplicaciones: "Sin código administrado", inicio `AlwaysRunning` e Idle Time-out en 0 (los procesos de cierre de asistencia, recordatorios y resumen diario viven dentro del sitio).
- Sitio con HTTPS (la API fuera de desarrollo exige https para los tokens).
- PostgreSQL con un usuario **sin** privilegios de superusuario ni `BYPASSRLS`: el aislamiento por empresa depende de la Row-Level Security.

**Variables de entorno o `appsettings.Production.json` (fuera del repositorio) — obligatorias**
| Clave | Qué es |
|---|---|
| `ConnectionStrings__Default` | Conexión a PostgreSQL |
| `Jwt__SigningKey` | Llave de tokens: 32+ caracteres aleatorios |
| `Integrity__Key` | Llave de firma de los registros (32+ bytes en Base64). **No la pierdas ni la cambies**: con otra llave, los registros anteriores dejan de verificarse |
| `AppUrl__BaseUrl` | Dirección pública con https, por ejemplo `https://accesos.empresa.com`. La API **no arranca** si es `localhost` o `http` |
| `Email__Enabled`, `Email__Host`, `Email__Port`, `Email__Username`, `Email__Password`, `Email__FromEmail` | Correo saliente (bienvenida, recuperación, recordatorios, resumen diario) |

**Opcionales:** `Platform__Currency` (MXN), `Jobs__PlatformDigestHour` (8), `Jobs__PlatformDigestTimeZone`, `Cors__Origins__0` (solo si la web se sirve desde otro dominio).

**Primer arranque**
1. Generar el script de la base: `dotnet ef migrations script --idempotent`, revisarlo y ejecutarlo (las migraciones **no** se aplican solas: `Database:MigrateOnStartup=false`).
2. Arrancar una vez con `Seed__Enabled=true` y `Seed__SuperAdminEmail` / `Seed__SuperAdminPassword` (crea el super administrador); después se desactiva.
3. Programar `scripts\backup.ps1` en el Programador de tareas.
4. Verificar: `https://tu-sitio/health/live` y `/health/ready`.

## Decisiones de seguridad

- Contraseñas con el hasher de ASP.NET Core Identity (PBKDF2-HMAC-SHA512 con sal por usuario) y política de 12 caracteres mínimo.
- Bloqueo temporal tras 5 intentos fallidos. Límite de peticiones por IP, más estricto en login.
- El refresh token se guarda solo como hash; si se reutiliza uno ya rotado se revocan todas las sesiones del usuario.
- Aislamiento por empresa mediante filtros globales de EF Core y verificación al guardar. Pendiente: Row-Level Security en PostgreSQL como segunda barrera.
- Registros de acceso inmutables y bitácora de auditoría automática.

## Pendiente (siguientes fases)

Frontend React, reportes PDF/Excel, carga masiva, notificaciones en tiempo real, Row-Level Security, pruebas de integración contra PostgreSQL real y pipeline de CI.
