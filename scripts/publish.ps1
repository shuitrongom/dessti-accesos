<#
.SYNOPSIS
  Genera el paquete de despliegue para IIS: API + aplicación web en una sola carpeta.

.DESCRIPTION
  1. Verifica: compila la solución y ejecuta todas las pruebas (backend y frontend). Si algo falla, se detiene.
  2. Compila la aplicación web (web/dist).
  3. Publica la API en Release y copia la aplicación web a su carpeta wwwroot.
  El resultado (por defecto .\artifacts\publish) se copia tal cual al sitio de IIS.
  No incluye secretos: la cadena de conexión, la clave JWT y el correo se configuran en el servidor
  (variables de entorno del grupo de aplicaciones o appsettings.Production.json fuera del repositorio).

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\scripts\publish.ps1
#>
[CmdletBinding()]
param(
    [string]$Output = '',
    [switch]$SkipTests,
    # No reinstala las dependencias del frontend (util si 'npm run dev' esta abierto: Windows no deja borrar sus archivos).
    [switch]$SkipInstall
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
# $PSScriptRoot no esta disponible en el valor por defecto de un parametro en Windows PowerShell 5.1.
if (-not $Output) { $Output = Join-Path $root 'artifacts\publish' }
$web = Join-Path $root 'web'
$api = Join-Path $root 'src\Dessti.Accesos.Api\Dessti.Accesos.Api.csproj'

function Step([string]$Text) { Write-Host "`n▶ $Text" -ForegroundColor Cyan }
function Check([string]$What) { if ($LASTEXITCODE -ne 0) { throw "$What falló (código $LASTEXITCODE)." } }

if (-not $SkipTests) {
    Step 'Pruebas del backend'
    & dotnet test (Join-Path $root 'Dessti.Accesos.slnx') -c Release --nologo
    Check 'Las pruebas del backend'
}

if (-not $SkipInstall) {
    Step 'Dependencias del frontend'
    & npm --prefix $web ci
    Check 'npm ci'
}

if (-not $SkipTests) {
    Step 'Pruebas del frontend'
    & npm --prefix $web test
    Check 'Las pruebas del frontend'
}

Step 'Compilación del frontend'
& npm --prefix $web run build
Check 'La compilación del frontend'

Step 'Publicación de la API'
if (Test-Path $Output) { Remove-Item $Output -Recurse -Force }
& dotnet publish $api -c Release -o $Output --nologo
Check 'dotnet publish'

# La configuracion de desarrollo (empresa demo, usuarios de prueba) no debe viajar al servidor.
Remove-Item (Join-Path $Output 'appsettings.Development.json') -Force -ErrorAction SilentlyContinue

Step 'Copia de la aplicación web a wwwroot'
$wwwroot = Join-Path $Output 'wwwroot'
New-Item -ItemType Directory -Force -Path $wwwroot | Out-Null
Copy-Item -Path (Join-Path $web 'dist\*') -Destination $wwwroot -Recurse -Force

Write-Host "`n✔ Paquete listo en: $Output" -ForegroundColor Green
Write-Host '  Copia su contenido al sitio de IIS. Configura en el servidor: ConnectionStrings__Default, Jwt__SigningKey, Email__*, AppUrl__BaseUrl.'
