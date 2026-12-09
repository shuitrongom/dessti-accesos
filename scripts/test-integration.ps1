<#
.SYNOPSIS
  Ejecuta las pruebas de integración contra la base PostgreSQL local.

.DESCRIPTION
  Lee la cadena de conexión de los user-secrets de la API (los que guarda setup-local.ps1) y la pasa a las
  pruebas por la variable DESSTI_IT_DB, sin mostrarla en pantalla. Las pruebas aplican migraciones pendientes
  (igual que la API al arrancar en desarrollo) y trabajan dentro de una transacción que se revierte.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\scripts\test-integration.ps1
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$apiProject = Join-Path $root 'src\Dessti.Accesos.Api\Dessti.Accesos.Api.csproj'
$testProject = Join-Path $root 'tests\Dessti.Accesos.Infrastructure.Tests\Dessti.Accesos.Infrastructure.Tests.csproj'

$raw = (& dotnet user-secrets list --json --project $apiProject) -join "`n"
if ($LASTEXITCODE -ne 0) { throw 'No se pudieron leer los user-secrets. Ejecuta primero scripts\setup-local.ps1.' }

# dotnet user-secrets envuelve el JSON entre //BEGIN y //END.
$json = ($raw -replace '(?s)^.*?//BEGIN', '' -replace '(?s)//END.*$', '').Trim()
$secrets = $json | ConvertFrom-Json
$connection = $secrets.'ConnectionStrings:Default'
if ([string]::IsNullOrWhiteSpace($connection)) { throw 'Falta ConnectionStrings:Default en los user-secrets.' }

$evidence = Join-Path ([IO.Path]::GetTempPath()) 'dessti-it-evidence.txt'
Remove-Item $evidence -ErrorAction SilentlyContinue

$env:DESSTI_IT_DB = $connection
$env:DESSTI_IT_REQUIRED = '1'
$env:DESSTI_IT_EVIDENCE = $evidence
try {
    & dotnet test $testProject -c Release --nologo
    $code = $LASTEXITCODE
    if ($code -eq 0 -and -not (Test-Path $evidence)) {
        Write-Host 'Las pruebas de integración no se ejecutaron contra la base.' -ForegroundColor Red
        exit 1
    }
    if (Test-Path $evidence) { Write-Host ("Evidencia: " + (Get-Content $evidence -Raw)) -ForegroundColor Green }
    exit $code
}
finally {
    Remove-Item Env:\DESSTI_IT_DB, Env:\DESSTI_IT_REQUIRED, Env:\DESSTI_IT_EVIDENCE -ErrorAction SilentlyContinue
}
