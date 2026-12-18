<#
.SYNOPSIS
  Neo · aggiorna dal repository GitHub e pubblica su IIS.

.DESCRIPTION
  1. Allinea la cartella sorgenti del server al ramo GitHub (clone la prima volta, poi fetch + reset).
  2. Se non ci sono commit nuovi si ferma (a meno di -Force).
  3. Esegue i test (salta con -SkipTests) e compila con "dotnet publish" in una cartella temporanea.
  4. Fa il backup del sito attuale, mette il sito offline (app_offline.htm), ferma il pool.
  5. Copia i file nuovi nella cartella del sito senza toccare appsettings.Production.json, App_Data e logs.
  6. Riavvia il pool, toglie app_offline.htm e controlla che il sito risponda.
     Se non risponde, ripristina il backup da solo.

  Le migrazioni del database partono da sole all'avvio di Neo.

.EXAMPLE
  .\publish.ps1
  .\publish.ps1 -Force                     # ripubblica anche senza commit nuovi
  .\publish.ps1 -Branch main -SkipTests
  .\publish.ps1 -InstallTask -EveryMinutes 30   # controlla GitHub ogni 30 minuti e pubblica se ci sono novità
  .\publish.ps1 -Rollback                  # rimette l'ultimo backup

.NOTES
  Esegui in PowerShell come Amministratore. Funziona con Windows PowerShell 5.1 e PowerShell 7.
  Serve: Git per Windows, .NET 10 SDK, IIS con .NET 10 Hosting Bundle.
  Repository privato: crea un token GitHub (fine-grained, solo lettura "Contents" su delphi131/Neo)
  e salvalo in C:\neo-publish\github-token.txt oppure nella variabile d'ambiente NEO_GITHUB_TOKEN.
#>
[CmdletBinding()]
param(
    [string]$RepoUrl      = "https://github.com/delphi131/Neo.git",
    [string]$Branch       = "claude/project-thread-l0zj5v",
    [string]$SourcePath   = "C:\neo-src",             # copia del repository allineata a GitHub
    [string]$SitePath     = "C:\iss-Site\neo",        # cartella del sito IIS
    [string]$Root         = "C:\neo-publish",         # build, backup e log delle pubblicazioni
    [string]$SiteName     = "Neo",
    [string]$AppPool      = "Neo",
    [string]$Project      = "src\Neo.Web\Neo.Web.csproj",
    [string]$HealthUrl    = "",                       # vuoto = ricavato dal binding del sito, pagina /accesso
    [int]$KeepBackups     = 5,
    [string]$TokenFile    = "C:\neo-publish\github-token.txt",
    [switch]$Force,
    [switch]$SkipTests,
    [switch]$Rollback,
    [switch]$InstallTask,
    [int]$EveryMinutes    = 60
)

$ErrorActionPreference = "Stop"
$BuildRoot  = Join-Path $Root "build"
$BackupRoot = Join-Path $Root "backup"
$LogRoot    = Join-Path $Root "logs"
$Stamp      = Get-Date -Format "yyyyMMdd-HHmmss"
$Preserve   = @("appsettings.Production.json", "App_Data", "logs", "app_offline.htm")

foreach ($d in @($Root, $BuildRoot, $BackupRoot, $LogRoot)) { if (-not (Test-Path $d)) { New-Item -ItemType Directory -Path $d | Out-Null } }
Start-Transcript -Path (Join-Path $LogRoot "publish-$Stamp.log") | Out-Null

function Step($text) { Write-Host ""; Write-Host "==> $text" -ForegroundColor Cyan }
function Fail($text) { Write-Host "ERRORE: $text" -ForegroundColor Red; Stop-Transcript | Out-Null; exit 1 }

function Assert-Admin {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    if (-not (New-Object Security.Principal.WindowsPrincipal $id).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        Fail "apri PowerShell come Amministratore."
    }
}

function Invoke-Git {
    # Funzione semplice (senza param) così argomenti come -e o -B arrivano a git così come sono.
    $GitArgs = @($args)
    $token = $env:NEO_GITHUB_TOKEN
    if (-not $token -and (Test-Path $TokenFile)) { $token = (Get-Content $TokenFile -Raw).Trim() }
    $all = @("-c", "safe.directory=*")   # l'attività pianificata gira come SYSTEM: evita l'errore "dubious ownership"
    if ($token) {
        # Il token passa solo come intestazione della richiesta: non viene salvato nella configurazione di git.
        $basic = [Convert]::ToBase64String([Text.Encoding]::ASCII.GetBytes("x-access-token:$token"))
        $all += @("-c", "http.extraHeader=Authorization: Basic $basic")
    }
    $all += $GitArgs
    & git @all
    if ($LASTEXITCODE -ne 0) { Fail "git $($GitArgs -join ' ') non riuscito." }
}

function Stop-Pool {
    Import-Module WebAdministration
    if ((Get-WebAppPoolState -Name $AppPool).Value -ne "Stopped") {
        Stop-WebAppPool -Name $AppPool
        $t = 0
        while ((Get-WebAppPoolState -Name $AppPool).Value -ne "Stopped" -and $t -lt 30) { Start-Sleep 1; $t++ }
    }
    Start-Sleep 2   # lascia a w3wp il tempo di rilasciare le DLL
}

function Start-Pool {
    Import-Module WebAdministration
    if ((Get-WebAppPoolState -Name $AppPool).Value -ne "Started") { Start-WebAppPool -Name $AppPool }
}

function Copy-Site($from, $to) {
    $xd = @(); $xf = @()
    foreach ($p in $Preserve) { if ($p -match '\.') { $xf += $p } else { $xd += $p } }
    # /MIR allinea la cartella; le esclusioni proteggono configurazione, chiavi e log del server.
    $rc = @($from, $to, "/MIR", "/R:3", "/W:2", "/NFL", "/NDL", "/NP", "/NJH")
    if ($xd.Count) { $rc += "/XD"; $rc += $xd }
    if ($xf.Count) { $rc += "/XF"; $rc += $xf }
    & robocopy @rc | Out-Host
    if ($LASTEXITCODE -ge 8) { Fail "copia dei file non riuscita (robocopy $LASTEXITCODE)." }
    $global:LASTEXITCODE = 0
}

function Get-HealthUrl {
    if ($HealthUrl) { return @{ Url = $HealthUrl; Host = $null } }
    Import-Module WebAdministration
    $b = Get-WebBinding -Name $SiteName | Sort-Object { if ($_.protocol -eq "http") { 0 } else { 1 } } | Select-Object -First 1
    $parts = $b.bindingInformation.Split(":")   # ip:porta:host
    $port = $parts[1]; $hostName = $parts[2]
    return @{ Url = "$($b.protocol)://localhost:$port/accesso"; Host = $hostName }
}

function Test-Site {
    $h = Get-HealthUrl
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    if ($h.Url -like "https*") { [Net.ServicePointManager]::ServerCertificateValidationCallback = { $true } }
    for ($i = 1; $i -le 12; $i++) {
        try {
            # HttpWebRequest permette di impostare l'host del binding anche chiamando localhost.
            $req = [Net.HttpWebRequest]::Create($h.Url)
            if ($h.Host) { $req.Host = $h.Host }
            $req.Timeout = 20000
            $res = $req.GetResponse()
            $code = [int]$res.StatusCode
            $res.Close()
            if ($code -eq 200) { Write-Host "Il sito risponde ($($h.Url))." -ForegroundColor Green; return $true }
            Write-Host "  tentativo ${i}/12: risposta $code"
        } catch { Write-Host "  tentativo ${i}/12: $($_.Exception.Message)" }
        Start-Sleep 5
    }
    return $false
}

function Restore-Backup($backup) {
    Step "Ripristino del backup $backup"
    Set-Content -Path (Join-Path $SitePath "app_offline.htm") -Value "<h1>Neo si sta aggiornando</h1>" -Encoding UTF8
    Stop-Pool
    Copy-Site $backup $SitePath
    Start-Pool
    Remove-Item (Join-Path $SitePath "app_offline.htm") -ErrorAction SilentlyContinue
}

Assert-Admin

# ---------------------------------------------------------------- operazioni speciali
if ($InstallTask) {
    Step "Creo l'attività pianificata 'Neo - aggiornamento' ogni $EveryMinutes minuti"
    $script = $MyInvocation.MyCommand.Path
    $argLine = "-NoProfile -ExecutionPolicy Bypass -File `"$script`" -Branch `"$Branch`" -SourcePath `"$SourcePath`" -Root `"$Root`" -SitePath `"$SitePath`" -SiteName `"$SiteName`" -AppPool `"$AppPool`""
    $action  = New-ScheduledTaskAction -Execute "powershell.exe" -Argument $argLine
    $trigger = New-ScheduledTaskTrigger -Once -At (Get-Date).AddMinutes(1) -RepetitionInterval (New-TimeSpan -Minutes $EveryMinutes)
    Register-ScheduledTask -TaskName "Neo - aggiornamento" -Action $action -Trigger $trigger -User "SYSTEM" -RunLevel Highest -Force | Out-Null
    Write-Host "Fatto. Ogni $EveryMinutes minuti controlla GitHub e pubblica solo se ci sono commit nuovi. Log in $LogRoot." -ForegroundColor Green
    Stop-Transcript | Out-Null; exit 0
}

if ($Rollback) {
    $last = Get-ChildItem $BackupRoot -Directory | Sort-Object Name -Descending | Select-Object -First 1
    if (-not $last) { Fail "nessun backup in $BackupRoot." }
    Restore-Backup $last.FullName
    if (Test-Site) { Write-Host "Ripristinato $($last.Name)." -ForegroundColor Green } else { Fail "il sito non risponde neanche dopo il ripristino: guarda $SitePath\logs." }
    Stop-Transcript | Out-Null; exit 0
}

# ---------------------------------------------------------------- 1. sorgenti da GitHub
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:DOTNET_NOLOGO = "1"
if (-not $env:DOTNET_CLI_HOME) { $env:DOTNET_CLI_HOME = Join-Path $Root "dotnet-home" }
foreach ($cmd in @("git", "dotnet")) { if (-not (Get-Command $cmd -ErrorAction SilentlyContinue)) { Fail "$cmd non è installato o non è nel PATH." } }

Step "Allineo $SourcePath al ramo $Branch di GitHub"
$isEmpty = (-not (Test-Path $SourcePath)) -or (-not (Get-ChildItem $SourcePath -Force | Select-Object -First 1))
if ($isEmpty) {
    Invoke-Git clone --branch $Branch $RepoUrl $SourcePath
    $changed = $true
} else {
    Push-Location $SourcePath
    if (-not (Test-Path (Join-Path $SourcePath ".git"))) {
        # Cartella già esistente ma non ancora collegata a GitHub: la collego e la allineo.
        Invoke-Git init
        Invoke-Git remote add origin $RepoUrl
        $before = ""
    } else {
        Invoke-Git remote set-url origin $RepoUrl
        $before = "$(Invoke-Git rev-parse HEAD)".Trim()
    }
    Invoke-Git fetch origin $Branch
    # La copia sul server è solo uno specchio di GitHub: eventuali modifiche locali vengono scartate.
    Invoke-Git checkout -B $Branch "origin/$Branch" --force
    Invoke-Git reset --hard "origin/$Branch"
    Invoke-Git clean -fdx -e "*.user"
    $after = "$(Invoke-Git rev-parse HEAD)".Trim()
    Pop-Location
    $changed = $before -ne $after
}
Push-Location $SourcePath
$commit = "$(Invoke-Git log -1 '--format=%h %s')".Trim()
Pop-Location
Write-Host "Versione: $commit"

if (-not $changed -and -not $Force) {
    Write-Host "Nessun commit nuovo: il sito è già aggiornato. Usa -Force per ripubblicare." -ForegroundColor Yellow
    Stop-Transcript | Out-Null; exit 0
}

# ---------------------------------------------------------------- 2. test e build
Push-Location $SourcePath
if (-not $SkipTests) {
    Step "Eseguo i test"
    & dotnet test --configuration Release --nologo --verbosity minimal
    if ($LASTEXITCODE -ne 0) { Pop-Location; Fail "i test non passano: il sito NON è stato toccato." }
}
$out = Join-Path $BuildRoot $Stamp
Step "Compilo in $out"
& dotnet publish $Project --configuration Release --output $out --nologo
if ($LASTEXITCODE -ne 0) { Pop-Location; Fail "compilazione non riuscita: il sito NON è stato toccato." }
Pop-Location

# ---------------------------------------------------------------- 3. backup
$backup = Join-Path $BackupRoot $Stamp
if (Test-Path (Join-Path $SitePath "Neo.Web.dll")) {
    Step "Backup del sito attuale in $backup"
    Copy-Site $SitePath $backup
} else {
    $backup = $null
    if (-not (Test-Path $SitePath)) { New-Item -ItemType Directory -Path $SitePath | Out-Null }
}

# ---------------------------------------------------------------- 4. pubblicazione
Step "Metto il sito offline e fermo il pool $AppPool"
Set-Content -Path (Join-Path $SitePath "app_offline.htm") -Encoding UTF8 -Value @"
<!DOCTYPE html><html lang="it"><meta charset="utf-8"><meta name="viewport" content="width=device-width">
<title>Neo</title><body style="background:#09081a;color:#f4f2ff;font-family:-apple-system,Segoe UI,sans-serif;display:grid;place-items:center;height:100vh;margin:0">
<div style="text-align:center"><h1>Neo si sta aggiornando</h1><p>Torna tra un minuto.</p></div></body></html>
"@
Stop-Pool

Step "Copio la nuova versione in $SitePath"
Copy-Site $out $SitePath
foreach ($d in @("App_Data", "logs")) {
    $p = Join-Path $SitePath $d
    if (-not (Test-Path $p)) { New-Item -ItemType Directory -Path $p | Out-Null }
    & icacls $p /grant "IIS AppPool\${AppPool}:(OI)(CI)M" | Out-Null
}
Set-Content -Path (Join-Path $SitePath "version.txt") -Value "$commit`r`n$Stamp" -Encoding UTF8

Step "Riavvio il pool e rimetto il sito online"
Start-Pool
Remove-Item (Join-Path $SitePath "app_offline.htm") -ErrorAction SilentlyContinue

# ---------------------------------------------------------------- 5. controllo e pulizia
Step "Controllo che il sito risponda"
if (-not (Test-Site)) {
    if ($backup) {
        Restore-Backup $backup
        if (Test-Site) { Fail "la nuova versione non partiva: ho rimesso la versione precedente. Guarda $SitePath\logs (attiva stdoutLogEnabled nel web.config)." }
    }
    Fail "il sito non risponde. Guarda $SitePath\logs e il Visualizzatore eventi."
}

Get-ChildItem $BuildRoot -Directory | Sort-Object Name -Descending | Select-Object -Skip 2 | Remove-Item -Recurse -Force
Get-ChildItem $BackupRoot -Directory | Sort-Object Name -Descending | Select-Object -Skip $KeepBackups | Remove-Item -Recurse -Force
Get-ChildItem $LogRoot -File | Sort-Object Name -Descending | Select-Object -Skip 50 | Remove-Item -Force

Write-Host ""
Write-Host "Neo pubblicato: $commit" -ForegroundColor Green
Stop-Transcript | Out-Null
