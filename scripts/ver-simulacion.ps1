<#
.SYNOPSIS
  Levanta la API apuntando a la base de simulacion para revisar los datos en la aplicacion.

.DESCRIPTION
  Toma la cadena de conexion de tus secretos, cambia solo el nombre de la base y arranca la API en Development.
  Tu base de trabajo ('dessti_accesos') no se toca. Cierra la terminal (Ctrl+C) para volver a la normalidad.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\scripts\ver-simulacion.ps1
#>
[CmdletBinding()]
param([string]$DbName = 'dessti_simulacion')

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$apiProject = Join-Path $root 'src\Dessti.Accesos.Api\Dessti.Accesos.Api.csproj'

if ($DbName -notmatch '(?i)sim') { throw "El nombre de la base debe contener 'sim'." }

[xml]$csproj = Get-Content $apiProject
$secretsId = ($csproj.Project.PropertyGroup | Where-Object { $_.UserSecretsId } | Select-Object -First 1).UserSecretsId
$secretsFile = Join-Path $env:APPDATA "Microsoft\UserSecrets\$secretsId\secrets.json"
$secrets = Get-Content $secretsFile -Raw | ConvertFrom-Json
$base = $secrets.'ConnectionStrings:Default'
if (-not $base) { throw 'Falta ConnectionStrings:Default en los secretos.' }
if (-not $secrets.'Integrity:Key') { throw 'Faltan las llaves estables. Ejecuta primero scripts\simular-datos.ps1.' }

$env:ConnectionStrings__Default = [regex]::Replace($base, '(?i)Database=[^;]+', "Database=$DbName")
$env:ASPNETCORE_ENVIRONMENT = 'Development'
Write-Host "API usando la base '$DbName'. Entra con admin@simulacion.test en http://localhost:5173" -ForegroundColor Green
& dotnet run --project $apiProject --launch-profile http
