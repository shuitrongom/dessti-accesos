<#
.SYNOPSIS
  Simula varios meses de uso real (100-150 empleados con horarios) en una base APARTE y prueba la integridad.

.DESCRIPTION
  Antes de pasar a produccion (IIS) sirve para comprobar, con volumen real, que todo funciona:
    - Crea la base 'dessti_simulacion' (no toca tu base de trabajo 'dessti_accesos').
    - Crea una empresa con N empleados: horarios de oficina, matutino, mixto con sabados y nocturno;
      modalidad oficina, hibrida (casa miercoles y viernes) y campo; altas y bajas a mitad del periodo;
      supervisores, festivos, retardos, faltas, salidas olvidadas e intentos fuera de geocerca.
    - Simula M meses de checadas firmadas con HMAC-SHA256 y calcula cada dia con la misma logica de la aplicacion.
    - Sella cada dia en una cadena SHA-256 y verifica la integridad.
    - Intenta "manipular" la base (modificar, borrar e insertar con fecha pasada) dentro de transacciones que se
      revierten, y confirma que cada alteracion se detecta.
  Termina con codigo 0 solo si todas las verificaciones pasan.

  Seguridad: solo corre en Development y solo contra una base cuyo nombre contiene 'sim'.

.PARAMETER Reiniciar
  Si la base de simulacion ya existe, la elimina y la crea de nuevo (solo la de simulacion).

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\scripts\simular-datos.ps1
  powershell -ExecutionPolicy Bypass -File .\scripts\simular-datos.ps1 -Empleados 100 -Meses 6 -Reiniciar
#>
[CmdletBinding()]
param(
    [ValidateRange(5, 2000)][int]$Empleados = 150,
    [ValidateRange(1, 12)][int]$Meses = 4,
    [int]$Semilla = 2026,
    [string]$DbName = 'dessti_simulacion',
    [string]$PgUser = 'postgres',
    [string]$PgHost = 'localhost',
    [int]$PgPort = 5432,
    [switch]$Reiniciar
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$root = Split-Path -Parent $PSScriptRoot
$apiProject = Join-Path $root 'src\Dessti.Accesos.Api\Dessti.Accesos.Api.csproj'

if ($DbName -notmatch '(?i)sim') { throw "El nombre de la base debe contener 'sim' para no mezclarla con datos reales." }
if ($DbName -notmatch '^[A-Za-z0-9_]+$') { throw 'El nombre de la base solo admite letras, numeros y guion bajo.' }

function Read-Secret([string]$Prompt) {
    $secure = Read-Host -Prompt $Prompt -AsSecureString
    $ptr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try { return [Runtime.InteropServices.Marshal]::PtrToStringBSTR($ptr) }
    finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($ptr) }
}

function Test-StrongPassword([string]$Value) {
    return ($Value.Length -ge 12) -and ($Value -cmatch '[a-z]') -and ($Value -cmatch '[A-Z]') -and ($Value -match '\d') -and ($Value -match '[^a-zA-Z0-9]')
}

function New-RandomBase64([int]$Bytes) {
    $buffer = New-Object byte[] $Bytes
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($buffer)
    return [Convert]::ToBase64String($buffer)
}

# 1. Secretos: conexion y llaves estables ------------------------------------------------------------
[xml]$csproj = Get-Content $apiProject
$secretsId = ($csproj.Project.PropertyGroup | Where-Object { $_.UserSecretsId } | Select-Object -First 1).UserSecretsId
$secretsFile = Join-Path $env:APPDATA "Microsoft\UserSecrets\$secretsId\secrets.json"
if (-not (Test-Path $secretsFile)) { throw 'No hay secretos configurados. Ejecuta primero scripts\setup-local.ps1.' }

$secrets = [ordered]@{}
(Get-Content $secretsFile -Raw | ConvertFrom-Json).PSObject.Properties | ForEach-Object { $secrets[$_.Name] = $_.Value }
$baseConnection = $secrets['ConnectionStrings:Default']
if (-not $baseConnection) { throw "Falta 'ConnectionStrings:Default' en los secretos. Ejecuta scripts\setup-local.ps1." }

# Sin llaves estables, cada reinicio de la API generaria llaves nuevas y las firmas guardadas dejarian de verificar.
$changed = $false
if (-not $secrets['Jwt:SigningKey']) { $secrets['Jwt:SigningKey'] = New-RandomBase64 48; $changed = $true }
if (-not $secrets['Integrity:Key']) { $secrets['Integrity:Key'] = New-RandomBase64 32; $changed = $true }
if ($changed) {
    [IO.File]::WriteAllText($secretsFile, ($secrets | ConvertTo-Json -Depth 5), (New-Object Text.UTF8Encoding($false)))
    Write-Host 'Se crearon llaves estables en los secretos (Jwt:SigningKey e Integrity:Key).' -ForegroundColor Yellow
    Write-Host '  Los registros firmados antes con la llave temporal de desarrollo ya no se podran verificar; los de la base de simulacion si.' -ForegroundColor Yellow
}

$simConnection = [regex]::Replace($baseConnection, '(?i)Database=[^;]+', "Database=$DbName")
if ($simConnection -eq $baseConnection -and $baseConnection -notmatch "(?i)Database=$DbName") { throw 'No se pudo derivar la cadena de conexion de simulacion.' }
$dbRole = [regex]::Match($baseConnection, '(?i)Username=([^;]+)').Groups[1].Value
if (-not $dbRole) { throw "No se encontro 'Username' en la cadena de conexion." }

# 2. Crear (o reiniciar) la base de simulacion ----------------------------------------------------------
$psql = Get-ChildItem 'C:\Program Files\PostgreSQL\*\bin\psql.exe' -ErrorAction SilentlyContinue | Sort-Object FullName -Descending | Select-Object -First 1
if (-not $psql) { throw 'No se encontro psql.exe en C:\Program Files\PostgreSQL.' }

function Invoke-Psql([string]$Sql) {
    $result = $Sql | & $psql.FullName -h $PgHost -p $PgPort -U $PgUser -d postgres -v ON_ERROR_STOP=1 -tA -q
    if ($LASTEXITCODE -ne 0) { throw "psql fallo (codigo $LASTEXITCODE)." }
    return ($result -join "`n").Trim()
}

Write-Host ''
Write-Host "Paso 1 de 3: base de datos '$DbName'" -ForegroundColor Cyan
# Primero se intenta sin contrasena (instalaciones locales con autenticacion de confianza); si no, se pide.
Remove-Item Env:\PGPASSWORD -ErrorAction SilentlyContinue
$null = 'SELECT 1;' | & $psql.FullName -h $PgHost -p $PgPort -U $PgUser -d postgres -w -tA -q 2>&1
if ($LASTEXITCODE -ne 0) {
    $env:PGPASSWORD = Read-Secret "Contrasena del usuario '$PgUser' de PostgreSQL"
}
try {
    $exists = (Invoke-Psql "SELECT 1 FROM pg_database WHERE datname = '$DbName';") -eq '1'
    if ($exists -and $Reiniciar) {
        Invoke-Psql "SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = '$DbName' AND pid <> pg_backend_pid();" | Out-Null
        Invoke-Psql "DROP DATABASE $DbName;" | Out-Null
        $exists = $false
        Write-Host '  Base de simulacion anterior eliminada.'
    }
    if ($exists) {
        throw "La base '$DbName' ya existe (probablemente con una simulacion previa). Vuelve a ejecutar con -Reiniciar para recrearla."
    }
    Invoke-Psql "CREATE DATABASE $DbName OWNER $dbRole ENCODING 'UTF8';" | Out-Null
    Write-Host "  Base '$DbName' creada." -ForegroundColor Green
}
finally {
    Remove-Item Env:\PGPASSWORD -ErrorAction SilentlyContinue
}

# 3. Contrasena de los usuarios de prueba -------------------------------------------------------------------
Write-Host ''
Write-Host 'Paso 2 de 3: usuarios de prueba' -ForegroundColor Cyan
Write-Host '  Se crean admin@simulacion.test (Admin), un supervisor y un empleado, todos con la misma contrasena.'
while ($true) {
    $simPassword = Read-Secret 'Contrasena para los usuarios de prueba (minimo 12 caracteres con mayuscula, minuscula, numero y simbolo)'
    if (Test-StrongPassword $simPassword) { break }
    Write-Host '  No cumple los requisitos. Intenta de nuevo.' -ForegroundColor Yellow
}

# 4. Simulacion -------------------------------------------------------------------------------------------------
Write-Host ''
Write-Host 'Paso 3 de 3: simulando (tarda unos minutos)' -ForegroundColor Cyan
$logDir = Join-Path $root 'logs'
New-Item -ItemType Directory -Path $logDir -Force | Out-Null
$logFile = Join-Path $logDir ("simulacion-{0:yyyyMMdd-HHmm}.txt" -f (Get-Date))

$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ConnectionStrings__Default = $simConnection
$env:Seed__Enabled = 'false'
$env:SIM_EMPLEADOS = "$Empleados"
$env:SIM_MESES = "$Meses"
$env:SIM_SEMILLA = "$Semilla"
$env:SIM_PASSWORD = $simPassword
try {
    # En Windows PowerShell 5.1, 'Stop' convertiria cualquier linea de stderr de dotnet en un error terminante.
    $ErrorActionPreference = 'Continue'
    & dotnet run --project $apiProject -c Release --no-launch-profile -- simular 2>&1 | ForEach-Object { "$_" } | Tee-Object -FilePath $logFile
    $exitCode = $LASTEXITCODE
}
finally {
    $ErrorActionPreference = 'Stop'
    foreach ($name in 'ASPNETCORE_ENVIRONMENT', 'ConnectionStrings__Default', 'Seed__Enabled', 'SIM_EMPLEADOS', 'SIM_MESES', 'SIM_SEMILLA', 'SIM_PASSWORD') {
        Remove-Item "Env:\$name" -ErrorAction SilentlyContinue
    }
}

Write-Host ''
Write-Host "Reporte guardado en: $logFile"
if ($exitCode -ne 0) {
    Write-Host 'La simulacion NO paso todas las verificaciones. Revisa el reporte antes de ir a IIS.' -ForegroundColor Red
    exit $exitCode
}

Write-Host 'Simulacion y pruebas de integridad correctas.' -ForegroundColor Green
Write-Host ''
Write-Host 'Para ver los datos en la aplicacion, apunta la API a la base de simulacion (en la terminal de la API):'
Write-Host "  `$env:ConnectionStrings__Default = '<tu cadena con Database=$DbName>'   # igual que la de tus secretos, cambiando Database"
Write-Host '  dotnet run --project src\Dessti.Accesos.Api --launch-profile http'
Write-Host 'Entra con admin@simulacion.test. Para volver a tus datos, cierra esa terminal o ejecuta: Remove-Item Env:\ConnectionStrings__Default'
