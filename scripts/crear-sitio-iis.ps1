<#
.SYNOPSIS
  Crea el sitio de Dessti Accesos en IIS (grupo de aplicaciones + sitio https) SIN modificar los demas sitios.

.DESCRIPTION
  Ejecutar en el SERVIDOR, en PowerShell como Administrador.
  Seguridad para no danar nada:
    - Solo CREA un grupo de aplicaciones y un sitio nuevos. Si ya existen con ese nombre, se detiene sin tocar nada.
    - Se detiene si el puerto ya lo usa otro sitio o proceso.
    - No toca ningun otro sitio, grupo, certificado ni enlace.
    - No instala nada (solo avisa si falta el Hosting Bundle o WebSocket).
  Con -Simular solo hace las verificaciones y muestra lo que haria.

.EXAMPLE
  .\crear-sitio-iis.ps1 -Simular
  .\crear-sitio-iis.ps1
  .\crear-sitio-iis.ps1 -Thumbprint 0123456789ABCDEF...   (si hay varios certificados validos)
#>
[CmdletBinding()]
param(
    [string]$SiteName = 'dessti-accesos',
    [string]$PhysicalPath = 'C:\inetpub\wwwroot\dessti-accesos',
    [string]$HostName = 'dess-ti.ddns.net',
    [int]$Port = 8011,
    [string]$Thumbprint = '',
    [switch]$Simular
)

$ErrorActionPreference = 'Stop'
$pool = $SiteName
$problems = New-Object System.Collections.Generic.List[string]

function Ok([string]$Text) { Write-Host "  [OK] $Text" -ForegroundColor Green }
function Warn([string]$Text) { Write-Host "  [!!] $Text" -ForegroundColor Yellow }
function Fail([string]$Text) { Write-Host "  [XX] $Text" -ForegroundColor Red; $script:problems.Add($Text) }

# 0. Administrador -----------------------------------------------------------------------------
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
if (-not (New-Object Security.Principal.WindowsPrincipal($identity)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Abre PowerShell como Administrador (clic derecho, Ejecutar como administrador).'
}
Import-Module WebAdministration

Write-Host ''
Write-Host "Verificaciones (sitio '$SiteName', puerto $Port, host $HostName)" -ForegroundColor Cyan

# 1. Archivos del sitio --------------------------------------------------------------------------
if (-not (Test-Path (Join-Path $PhysicalPath 'web.config'))) { Fail "No existe $PhysicalPath\web.config. Copia ahi el contenido de la carpeta 'publish'." } else { Ok 'web.config presente' }
if (-not (Test-Path (Join-Path $PhysicalPath 'Dessti.Accesos.Api.dll'))) { Fail 'Falta Dessti.Accesos.Api.dll en la carpeta del sitio.' } else { Ok 'Dessti.Accesos.Api.dll presente' }
if (-not (Test-Path (Join-Path $PhysicalPath 'wwwroot\index.html'))) { Fail 'Falta wwwroot\index.html (la parte web).' } else { Ok 'Aplicacion web presente' }

$settingsFile = Join-Path $PhysicalPath 'appsettings.Production.json'
if (-not (Test-Path $settingsFile)) {
    Fail 'Falta appsettings.Production.json (lo genera scripts\generar-config-prod.ps1 en tu PC).'
}
else {
    $settings = Get-Content $settingsFile -Raw | ConvertFrom-Json
    $expected = "https://${HostName}:$Port"
    if ($settings.AppUrl.BaseUrl -ne $expected) { Fail "AppUrl.BaseUrl es '$($settings.AppUrl.BaseUrl)' y debe ser '$expected'." } else { Ok "AppUrl.BaseUrl = $expected" }
    if (-not $settings.ConnectionStrings.Default) { Fail 'Falta ConnectionStrings.Default.' } else { Ok 'Cadena de conexion configurada' }
    if (-not $settings.Integrity.Key -or -not $settings.Jwt.SigningKey) { Fail 'Faltan Integrity.Key o Jwt.SigningKey.' } else { Ok 'Llaves de firma configuradas' }
    if ($settings.Seed.AdminEmail -or $settings.Seed.AdminPassword) { Fail 'El bloque Seed trae AdminEmail/AdminPassword: eso crearia una empresa demo. Quitalos.' }
    if ($settings.Seed.Enabled) { Warn 'Seed.Enabled = true: en este primer arranque solo se crea el super administrador. Quita el bloque Seed despues.' }
}

# 2. Requisitos del servidor (solo se verifica) ----------------------------------------------------
if (Get-WebGlobalModule -Name 'AspNetCoreModuleV2' -ErrorAction SilentlyContinue) { Ok 'ASP.NET Core Module V2 instalado' } else { Fail 'Falta el .NET 10 Hosting Bundle (AspNetCoreModuleV2). Instalalo y ejecuta iisreset.' }

$runtimes = & dotnet --list-runtimes 2>$null
if ($runtimes -match 'Microsoft\.AspNetCore\.App 10\.') { Ok 'Runtime ASP.NET Core 10 instalado' } else { Fail 'No se encontro Microsoft.AspNetCore.App 10.x (instala el Hosting Bundle de .NET 10).' }

$ws = Get-WindowsFeature -Name Web-WebSockets -ErrorAction SilentlyContinue
if ($ws -and -not $ws.Installed) { Warn 'La caracteristica WebSocket de IIS no esta instalada (el tiempo real usara un metodo mas lento). Instala: Install-WindowsFeature Web-WebSockets' } else { Ok 'WebSocket de IIS disponible' }

# 3. Nada que chocar con lo existente --------------------------------------------------------------
if (Test-Path "IIS:\Sites\$SiteName") { Fail "Ya existe un sitio llamado '$SiteName'. No se modifica; elige otro -SiteName o eliminalo tu mismo." } else { Ok "El sitio '$SiteName' no existe todavia" }
if (Test-Path "IIS:\AppPools\$pool") { Fail "Ya existe un grupo de aplicaciones '$pool'. No se modifica." } else { Ok "El grupo '$pool' no existe todavia" }

$usedBy = Get-WebBinding | Where-Object { $_.bindingInformation -match "^[^:]*:${Port}:" } | ForEach-Object { $_.ItemXPath -replace ".*@name='([^']+)'.*", '$1' }
if ($usedBy) { Fail "El puerto $Port ya lo usa el sitio: $($usedBy -join ', ')." } else { Ok "Ningun sitio de IIS usa el puerto $Port" }
$listener = Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue
if ($listener) { Fail "El puerto $Port ya esta en escucha (proceso $($listener[0].OwningProcess))." } else { Ok "El puerto $Port esta libre" }

# 4. Certificado -----------------------------------------------------------------------------------
$now = Get-Date
$certs = @('My', 'WebHosting' | ForEach-Object {
        $storeName = $_
        Get-ChildItem "Cert:\LocalMachine\$storeName" -ErrorAction SilentlyContinue |
            Where-Object { $_.HasPrivateKey -and $_.NotAfter -gt $now } |
            ForEach-Object { $_ | Add-Member -NotePropertyName StoreName -NotePropertyValue $storeName -PassThru }
    })
if ($Thumbprint) {
    $cert = $certs | Where-Object { $_.Thumbprint -eq ($Thumbprint -replace '\s', '').ToUpperInvariant() } | Select-Object -First 1
    if (-not $cert) { Fail 'El Thumbprint indicado no existe en LocalMachine\My (o vencio / no tiene llave privada).' }
}
else {
    $matching = @($certs | Where-Object {
            $names = @($_.DnsNameList | ForEach-Object { $_.Unicode })
            ($names -contains $HostName) -or
            (@($names | Where-Object { $_.StartsWith('*.') -and $HostName.EndsWith($_.Substring(1)) }).Count -gt 0) -or
            ($_.Subject -match [regex]::Escape($HostName))
        })
    if ($matching.Count -eq 1) { $cert = $matching[0] }
    elseif ($matching.Count -gt 1) {
        Fail 'Hay varios certificados validos para ese nombre; vuelve a ejecutar con -Thumbprint:'
        $matching | ForEach-Object { Write-Host ("       {0}  vence {1:yyyy-MM-dd}  {2}" -f $_.Thumbprint, $_.NotAfter, $_.Subject) }
    }
    else {
        Fail "No hay un certificado vigente para '$HostName' en LocalMachine\My. Certificados disponibles:"
        $certs | ForEach-Object { Write-Host ("       {0}  vence {1:yyyy-MM-dd}  {2}" -f $_.Thumbprint, $_.NotAfter, $_.Subject) }
    }
}
if ($cert) { Ok ("Certificado: {0} (vence {1:yyyy-MM-dd}, almacen {2})" -f $cert.Subject, $cert.NotAfter, $cert.StoreName) }

# Si http.sys ya tiene un certificado enlazado a este puerto (de un sitio retirado), se reutiliza solo si es el mismo.
$existingHash = $null
$sslInfo = (& netsh http show sslcert ipport=0.0.0.0:$Port) -join "`n"
if ($sslInfo -match '(?m)^\s*Hash del certificado\s*:\s*([0-9a-fA-F]{40})' -or $sslInfo -match '(?m)^\s*Certificate Hash\s*:\s*([0-9a-fA-F]{40})') { $existingHash = $Matches[1].ToUpperInvariant() }
if ($existingHash -and $cert -and $existingHash -ne $cert.Thumbprint) {
    Fail "El puerto $Port ya tiene enlazado otro certificado ($existingHash). Usa ese con -Thumbprint, o quitalo con: netsh http delete sslcert ipport=0.0.0.0:$Port (solo si ningun sitio lo usa)."
}

# 5. Resultado de las verificaciones -----------------------------------------------------------------
if ($problems.Count -gt 0) {
    Write-Host ''
    Write-Host "No se creo nada. Corrige $($problems.Count) punto(s) marcados [XX] y vuelve a ejecutar." -ForegroundColor Red
    exit 1
}
if ($Simular) {
    Write-Host ''
    Write-Host 'Simulacion terminada: todo en orden. Ejecuta de nuevo sin -Simular para crear el sitio.' -ForegroundColor Green
    exit 0
}

# 6. Crear -------------------------------------------------------------------------------------------
Write-Host ''
Write-Host 'Creando...' -ForegroundColor Cyan

New-Item -ItemType Directory -Path (Join-Path $PhysicalPath 'logs') -Force | Out-Null

New-WebAppPool -Name $pool | Out-Null
Set-ItemProperty "IIS:\AppPools\$pool" -Name managedRuntimeVersion -Value ''
Set-ItemProperty "IIS:\AppPools\$pool" -Name startMode -Value 'AlwaysRunning'
Set-ItemProperty "IIS:\AppPools\$pool" -Name processModel.idleTimeout -Value ([TimeSpan]::Zero)
Ok "Grupo de aplicaciones '$pool' (sin codigo administrado, AlwaysRunning, inactividad 0)"

# El sitio nace con un enlace temporal en el puerto; se reemplaza enseguida por el https.
New-Website -Name $SiteName -PhysicalPath $PhysicalPath -ApplicationPool $pool -Port $Port -Force | Out-Null
Get-WebBinding -Name $SiteName | Remove-WebBinding
New-WebBinding -Name $SiteName -Protocol https -Port $Port -IPAddress '*' | Out-Null
if ($existingHash -eq $cert.Thumbprint) {
    Ok 'El certificado ya estaba enlazado al puerto; IIS lo reutiliza'
}
else {
    (Get-WebBinding -Name $SiteName -Protocol https).AddSslCertificate($cert.Thumbprint, $cert.StoreName)
}
Set-ItemProperty "IIS:\Sites\$SiteName" -Name applicationDefaults.preloadEnabled -Value $true
Ok "Sitio '$SiteName' con enlace https en el puerto $Port y su certificado"

$null = & icacls $PhysicalPath /grant "IIS AppPool\${pool}:(OI)(CI)RX" /T /C
$null = & icacls (Join-Path $PhysicalPath 'logs') /grant "IIS AppPool\${pool}:(OI)(CI)M" /T /C
Ok 'Permisos: lectura en el sitio y modificacion en logs'

$rule = "Dessti Accesos $Port"
if (-not (Get-NetFirewallRule -DisplayName $rule -ErrorAction SilentlyContinue)) {
    New-NetFirewallRule -DisplayName $rule -Direction Inbound -Action Allow -Protocol TCP -LocalPort $Port | Out-Null
    Ok "Regla de firewall '$rule'"
}

Start-WebAppPool -Name $pool
Start-Website -Name $SiteName

# 7. Prueba ------------------------------------------------------------------------------------------
Write-Host ''
Write-Host 'Probando (puede tardar unos segundos en el primer arranque)...' -ForegroundColor Cyan
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
[Net.ServicePointManager]::ServerCertificateValidationCallback = { $true }   # solo para esta prueba local
foreach ($path in '/health/live', '/health/ready') {
    $done = $false
    for ($i = 1; $i -le 12 -and -not $done; $i++) {
        try {
            $response = Invoke-WebRequest -Uri "https://localhost:$Port$path" -UseBasicParsing -TimeoutSec 20
            Ok "$path -> $($response.StatusCode) $($response.Content)"
            $done = $true
        }
        catch { Start-Sleep -Seconds 5 }
    }
    if (-not $done) { Warn "$path no respondio. Revisa la carpeta logs y el Visor de eventos (Aplicacion)." }
}

Write-Host ''
Write-Host "Listo. Abre https://${HostName}:$Port" -ForegroundColor Green
Write-Host 'Despues del primer ingreso: quita el bloque "Seed" de appsettings.Production.json y recicla el grupo.'
