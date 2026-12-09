<#
.SYNOPSIS
  Respaldo de la base de Dessti Accesos con verificación y rotación.

.DESCRIPTION
  1. Genera un respaldo en formato personalizado de PostgreSQL (pg_dump -Fc, comprimido).
  2. Lo verifica leyendo su índice (pg_restore --list): un respaldo que no se puede leer no cuenta.
  3. Calcula su huella SHA-256 y la guarda junto al archivo (.sha256).
  4. Borra los respaldos más antiguos que -RetentionDays (nunca el recién creado).
  Con -RestoreTest restaura el respaldo en una base temporal, cuenta los registros de acceso y la elimina:
  es la única forma de saber que el respaldo realmente sirve.

  La contraseña no va en la línea de comandos: usa la variable PGPASSWORD o el archivo pgpass de PostgreSQL.
  La LFT pide conservar los registros de jornada el último año de la relación laboral y uno más: usa una retención
  local corta y copia los respaldos a un almacenamiento externo con retención de al menos 2 años.
  Respalda también, por separado y cifrada, la llave Integrity:Key: sin ella las firmas no se pueden verificar.

.EXAMPLE
  $env:PGPASSWORD = '...'; .\backup.ps1 -Database dessti_accesos -User dessti_backup -Destination D:\Respaldos -RestoreTest

.EXAMPLE
  Tarea programada diaria (Programador de tareas de Windows):
  powershell -NoProfile -ExecutionPolicy Bypass -File C:\dessti\scripts\backup.ps1 -Database dessti_accesos -User dessti_backup -Destination D:\Respaldos
#>
[CmdletBinding()]
param(
    [string] $PgHost = 'localhost',
    [int] $Port = 5432,
    [Parameter(Mandatory)] [string] $Database,
    [Parameter(Mandatory)] [string] $User,
    [Parameter(Mandatory)] [string] $Destination,
    [ValidateRange(1, 3650)] [int] $RetentionDays = 30,
    [switch] $RestoreTest,
    # Carpeta de los binarios de PostgreSQL si no están en el PATH (por ejemplo C:\Program Files\PostgreSQL\17\bin).
    [string] $PgBin = ''
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Find-PgTool([string] $name) {
    if ($PgBin) {
        $candidate = Join-Path $PgBin "$name.exe"
        if (Test-Path $candidate) { return $candidate }
    }
    $command = Get-Command $name -ErrorAction SilentlyContinue
    if ($command) { return $command.Source }
    $installed = Get-ChildItem 'C:\Program Files\PostgreSQL\*\bin' -Directory -ErrorAction SilentlyContinue |
        Sort-Object { [int]($_.Parent.Name -replace '\D', '') } -Descending |
        ForEach-Object { Join-Path $_.FullName "$name.exe" } |
        Where-Object { Test-Path $_ } |
        Select-Object -First 1
    if ($installed) { return $installed }
    throw "No se encontró $name. Instala las herramientas de PostgreSQL o indica -PgBin."
}

$pgDump = Find-PgTool 'pg_dump'
$pgRestore = Find-PgTool 'pg_restore'

New-Item -ItemType Directory -Force -Path $Destination | Out-Null
$stamp = Get-Date -Format 'yyyyMMdd_HHmmss'
$file = Join-Path $Destination "dessti_${Database}_$stamp.dump"

Write-Host "Respaldando $Database en $file ..."
& $pgDump --host=$PgHost --port=$Port --username=$User --format=custom --compress=9 --no-owner --no-privileges --file=$file $Database
if ($LASTEXITCODE -ne 0) { throw "pg_dump terminó con código $LASTEXITCODE." }

# Un respaldo ilegible no es un respaldo.
& $pgRestore --list $file | Out-Null
if ($LASTEXITCODE -ne 0) { Remove-Item $file -Force; throw 'El respaldo generado no se pudo leer; se eliminó.' }

$hash = (Get-FileHash -Algorithm SHA256 -Path $file).Hash
Set-Content -Path "$file.sha256" -Value "$hash  $(Split-Path $file -Leaf)" -Encoding ascii
$sizeMb = [math]::Round((Get-Item $file).Length / 1MB, 2)
Write-Host "Respaldo verificado: $sizeMb MB · SHA-256 $hash"

if ($RestoreTest) {
    $psql = Find-PgTool 'psql'
    $createdb = Find-PgTool 'createdb'
    $dropdb = Find-PgTool 'dropdb'
    $testDb = "dessti_restore_test_$stamp"
    Write-Host "Prueba de restauración en $testDb ..."
    & $createdb --host=$PgHost --port=$Port --username=$User $testDb
    if ($LASTEXITCODE -ne 0) { throw 'No se pudo crear la base temporal (el usuario necesita CREATEDB).' }
    try {
        & $pgRestore --host=$PgHost --port=$Port --username=$User --dbname=$testDb --no-owner --no-privileges --exit-on-error $file
        if ($LASTEXITCODE -ne 0) { throw "pg_restore terminó con código $LASTEXITCODE." }
        # La RLS está forzada incluso para el dueño: se activa el alcance de sistema solo en esta sesión para contar todo.
        $count = & $psql --host=$PgHost --port=$Port --username=$User --dbname=$testDb --quiet --tuples-only --no-align `
            --command="SET app.bypass_rls = 'on'" --command='SELECT count(*) FROM access_events;'
        if ($LASTEXITCODE -ne 0) { throw 'No se pudo consultar la base restaurada.' }
        Write-Host "Restauración correcta: $($count.Trim()) registros de acceso."
    }
    finally {
        & $dropdb --host=$PgHost --port=$Port --username=$User --if-exists $testDb | Out-Null
    }
}

# Rotación: solo archivos de este script y de esta base, nunca el recién creado.
$limit = (Get-Date).AddDays(-$RetentionDays)
Get-ChildItem -Path $Destination -Filter "dessti_${Database}_*.dump" |
    Where-Object { $_.FullName -ne $file -and $_.LastWriteTime -lt $limit } |
    ForEach-Object {
        Remove-Item $_.FullName -Force
        Remove-Item "$($_.FullName).sha256" -Force -ErrorAction SilentlyContinue
        Write-Host "Eliminado por antigüedad: $($_.Name)"
    }

Write-Host 'Listo.'
