<#
.SYNOPSIS
  Genera el appsettings.Production.json del servidor con llaves aleatorias nuevas.

.DESCRIPTION
  Crea 'artifacts\appsettings.Production.json' con:
    - Cadena de conexion a PostgreSQL (la contrasena se pide aqui y no se muestra).
    - Jwt:SigningKey e Integrity:Key aleatorias (se generan UNA vez; guardalas en un lugar seguro).
    - AppUrl:BaseUrl con https y el puerto del sitio.
    - Alta del super administrador (solo para el primer arranque; despues se quita el bloque "Seed").
  El archivo NO se sube al repositorio: se copia a mano a la carpeta del sitio en el servidor.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\scripts\generar-config-prod.ps1 -Host accesos.midominio.com -Port 8011
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$HostName,
    [int]$Port = 8011,
    [string]$DbHost = 'localhost',
    [int]$DbPort = 5432,
    [string]$DbName = 'dessti_accesos',
    [string]$DbUser = 'dessti_app',
    [string]$SuperAdminEmail = 'superadmin@dessti.local'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

function Read-Secret([string]$Prompt) {
    $secure = Read-Host -Prompt $Prompt -AsSecureString
    $ptr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try { return [Runtime.InteropServices.Marshal]::PtrToStringBSTR($ptr) }
    finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($ptr) }
}

function New-RandomBase64([int]$Bytes) {
    $buffer = New-Object byte[] $Bytes
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($buffer)
    return [Convert]::ToBase64String($buffer)
}

function Test-StrongPassword([string]$Value) {
    return ($Value.Length -ge 12) -and ($Value -cmatch '[a-z]') -and ($Value -cmatch '[A-Z]') -and ($Value -match '\d') -and ($Value -match '[^a-zA-Z0-9]')
}

if ($HostName -match '(?i)^(localhost|127\.|::1)') { throw 'El host debe ser el nombre publico del servidor, no localhost.' }

$dbPassword = Read-Secret "Contrasena del rol '$DbUser' de PostgreSQL (la que usaras en el servidor)"
while ($true) {
    $adminPassword = Read-Secret 'Contrasena del super administrador (12+ caracteres con mayuscula, minuscula, numero y simbolo)'
    if (Test-StrongPassword $adminPassword) { break }
    Write-Host '  No cumple los requisitos. Intenta de nuevo.' -ForegroundColor Yellow
}

$config = [ordered]@{
    ConnectionStrings = [ordered]@{ Default = "Host=$DbHost;Port=$DbPort;Database=$DbName;Username=$DbUser;Password=$dbPassword" }
    Jwt               = [ordered]@{ SigningKey = (New-RandomBase64 48) }
    Integrity         = [ordered]@{ Key = (New-RandomBase64 32) }
    AppUrl            = [ordered]@{ BaseUrl = "https://${HostName}:$Port" }
    Database          = [ordered]@{ MigrateOnStartup = $false }
    Seed              = [ordered]@{ Enabled = $true; SuperAdminEmail = $SuperAdminEmail; SuperAdminPassword = $adminPassword }
    Email             = [ordered]@{ Enabled = $false }
}

$out = Join-Path $root 'artifacts'
New-Item -ItemType Directory -Path $out -Force | Out-Null
$file = Join-Path $out 'appsettings.Production.json'
[IO.File]::WriteAllText($file, ($config | ConvertTo-Json -Depth 5), (New-Object Text.UTF8Encoding($false)))

Write-Host ''
Write-Host "Listo: $file" -ForegroundColor Green
Write-Host '  1) Copialo a la carpeta del sitio en el servidor y borra la copia de tu PC.'
Write-Host '  2) GUARDA una copia de Integrity:Key y Jwt:SigningKey en un gestor de contrasenas.'
Write-Host '     Si pierdes Integrity:Key, los registros ya firmados dejan de poder verificarse.'
Write-Host '  3) Tras el primer arranque exitoso, quita el bloque "Seed" del archivo del servidor.'
