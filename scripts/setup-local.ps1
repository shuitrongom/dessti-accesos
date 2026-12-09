<#
.SYNOPSIS
  Prepara el entorno local de Dessti Accesos: crea el rol y la base en PostgreSQL y guarda los secretos.

.DESCRIPTION
  - Pide la contrasena del usuario administrador de PostgreSQL (la que definiste al instalarlo).
  - Crea (o actualiza) el rol 'dessti_app' con una contrasena aleatoria y la base 'dessti_accesos'.
  - Pide las contrasenas del super administrador y del administrador de la empresa demo.
  - Guarda todo en 'user-secrets' (fuera del repositorio). Ninguna contrasena se escribe en archivos del proyecto.
  - Es seguro volver a ejecutarlo: no borra datos ni elimina la base.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\scripts\setup-local.ps1
#>
[CmdletBinding()]
param(
    [string]$PgUser = 'postgres',
    [string]$PgHost = 'localhost',
    [int]$PgPort = 5432,
    [string]$DbName = 'dessti_accesos',
    [string]$DbRole = 'dessti_app'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$apiProject = Join-Path $root 'src\Dessti.Accesos.Api\Dessti.Accesos.Api.csproj'

function Read-Secret([string]$Prompt) {
    $secure = Read-Host -Prompt $Prompt -AsSecureString
    $ptr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try { return [Runtime.InteropServices.Marshal]::PtrToStringBSTR($ptr) }
    finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($ptr) }
}

function Test-StrongPassword([string]$Value) {
    return ($Value.Length -ge 12) -and ($Value -cmatch '[a-z]') -and ($Value -cmatch '[A-Z]') -and ($Value -match '\d') -and ($Value -match '[^a-zA-Z0-9]')
}

function Read-NewPassword([string]$Label) {
    while ($true) {
        $first = Read-Secret "$Label (minimo 12 caracteres con mayuscula, minuscula, numero y simbolo)"
        if (-not (Test-StrongPassword $first)) {
            Write-Host '  La contrasena no cumple los requisitos. Intenta de nuevo.' -ForegroundColor Yellow
            continue
        }
        $second = Read-Secret "Confirma la contrasena de $Label"
        if ($first -ne $second) {
            Write-Host '  Las contrasenas no coinciden. Intenta de nuevo.' -ForegroundColor Yellow
            continue
        }
        return $first
    }
}

function New-RandomPassword([int]$Length = 28) {
    $alphabet = 'abcdefghijkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789'
    $bytes = New-Object byte[] $Length
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    return -join ($bytes | ForEach-Object { $alphabet[$_ % $alphabet.Length] })
}

# 1. Localizar psql ---------------------------------------------------------------------------
$psql = Get-ChildItem 'C:\Program Files\PostgreSQL\*\bin\psql.exe' -ErrorAction SilentlyContinue |
    Sort-Object FullName -Descending | Select-Object -First 1
if (-not $psql) { throw 'No se encontro psql.exe en C:\Program Files\PostgreSQL. Verifica que PostgreSQL este instalado.' }
Write-Host "PostgreSQL: $($psql.FullName)"

function Invoke-Psql([string]$Sql, [string]$Database = 'postgres') {
    $result = $Sql | & $psql.FullName -h $PgHost -p $PgPort -U $PgUser -d $Database -v ON_ERROR_STOP=1 -tA -q
    if ($LASTEXITCODE -ne 0) { throw "psql fallo (codigo $LASTEXITCODE). Revisa el mensaje anterior." }
    return ($result -join "`n").Trim()
}

# 2. Conectar y crear rol/base ------------------------------------------------------------------
Write-Host ''
Write-Host "Paso 1 de 3: base de datos" -ForegroundColor Cyan
$env:PGPASSWORD = Read-Secret "Contrasena del usuario '$PgUser' de PostgreSQL"
try {
    if ((Invoke-Psql 'SELECT 1;') -ne '1') { throw 'No se pudo conectar a PostgreSQL.' }
    Write-Host '  Conexion correcta.' -ForegroundColor Green

    $dbPassword = New-RandomPassword
    $escaped = $dbPassword.Replace("'", "''")

    if ((Invoke-Psql "SELECT 1 FROM pg_roles WHERE rolname = '$DbRole';") -eq '1') {
        Invoke-Psql "ALTER ROLE $DbRole WITH LOGIN PASSWORD '$escaped';" | Out-Null
        Write-Host "  Rol '$DbRole' ya existia: se renovo su contrasena."
    } else {
        Invoke-Psql "CREATE ROLE $DbRole WITH LOGIN PASSWORD '$escaped';" | Out-Null
        Write-Host "  Rol '$DbRole' creado."
    }

    if ((Invoke-Psql "SELECT 1 FROM pg_database WHERE datname = '$DbName';") -eq '1') {
        Write-Host "  La base '$DbName' ya existia: no se modifico."
    } else {
        Invoke-Psql "CREATE DATABASE $DbName OWNER $DbRole ENCODING 'UTF8';" | Out-Null
        Write-Host "  Base '$DbName' creada."
    }
}
finally {
    Remove-Item Env:\PGPASSWORD -ErrorAction SilentlyContinue
}

# 3. Contrasenas de la aplicacion ---------------------------------------------------------------
Write-Host ''
Write-Host 'Paso 2 de 3: contrasenas de la aplicacion' -ForegroundColor Cyan
Write-Host '  Super administrador: superadmin@dessti.local'
$superAdminPassword = Read-NewPassword 'super administrador'
Write-Host '  Administrador de la empresa demo: admin@demo.local'
$adminPassword = Read-NewPassword 'administrador de la empresa demo'

# 4. Guardar en user-secrets ----------------------------------------------------------------------
Write-Host ''
Write-Host 'Paso 3 de 3: guardando secretos' -ForegroundColor Cyan
& dotnet user-secrets init --project $apiProject | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'No se pudo inicializar user-secrets.' }

[xml]$csproj = Get-Content $apiProject
$secretsId = ($csproj.Project.PropertyGroup | Where-Object { $_.UserSecretsId } | Select-Object -First 1).UserSecretsId
if (-not $secretsId) { throw 'No se encontro el UserSecretsId del proyecto.' }

$secretsDir = Join-Path $env:APPDATA "Microsoft\UserSecrets\$secretsId"
New-Item -ItemType Directory -Path $secretsDir -Force | Out-Null
$secretsFile = Join-Path $secretsDir 'secrets.json'

# Se escribe el JSON directamente para que los simbolos de las contrasenas no se alteren por el interprete de comandos.
$data = [ordered]@{}
if (Test-Path $secretsFile) {
    (Get-Content $secretsFile -Raw | ConvertFrom-Json).PSObject.Properties | ForEach-Object { $data[$_.Name] = $_.Value }
}
$data['ConnectionStrings:Default'] = "Host=$PgHost;Port=$PgPort;Database=$DbName;Username=$DbRole;Password=$dbPassword"
$data['Seed:SuperAdminPassword'] = $superAdminPassword
$data['Seed:AdminPassword'] = $adminPassword
[IO.File]::WriteAllText($secretsFile, ($data | ConvertTo-Json -Depth 5), (New-Object Text.UTF8Encoding($false)))

Write-Host '  Secretos guardados fuera del repositorio.' -ForegroundColor Green
Write-Host ''
Write-Host 'Listo. Ahora abre DOS terminales:' -ForegroundColor Green
Write-Host "  1) API:  dotnet run --project `"$apiProject`" --launch-profile http"
Write-Host "  2) Web:  npm --prefix `"$(Join-Path $root 'web')`" run dev"
Write-Host ''
Write-Host 'Abre http://localhost:5173 e inicia sesion con:'
Write-Host '  superadmin@dessti.local  (panel de la plataforma)'
Write-Host '  admin@demo.local         (empresa demo)'
