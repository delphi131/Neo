<#
  Neo · configurazione di IIS e SQL Server su Windows Server / Windows 10-11.
  Esegui in PowerShell come Amministratore, dalla cartella che contiene la build pubblicata:

    .\setup-iis.ps1 -SitePath "C:\iss-Site\neo" -HostName "neo.miodominio.it" -SqlServer "localhost"

  Prerequisiti: IIS attivo, ".NET 10 Hosting Bundle" installato, SQL Server raggiungibile.
#>
param(
    [string]$SitePath = "C:\iss-Site\neo",
    [string]$SiteName = "Neo",
    [string]$HostName = "",
    [int]$Port = 80,
    [string]$SqlServer = "localhost",
    [string]$Database = "Neo"
)
$ErrorActionPreference = "Stop"
Import-Module WebAdministration

# 1. Application pool senza codice gestito (ASP.NET Core gira fuori processo CLR di IIS)
if (-not (Test-Path "IIS:\AppPools\$SiteName")) { New-WebAppPool -Name $SiteName | Out-Null }
Set-ItemProperty "IIS:\AppPools\$SiteName" -Name managedRuntimeVersion -Value ""
Set-ItemProperty "IIS:\AppPools\$SiteName" -Name processModel.loadUserProfile -Value $true
Set-ItemProperty "IIS:\AppPools\$SiteName" -Name startMode -Value "AlwaysRunning"
# Neo resta sempre acceso: serve per mandare le notifiche anche quando nessuno apre il sito.
Set-ItemProperty "IIS:\AppPools\$SiteName" -Name processModel.idleTimeout -Value ([TimeSpan]::Zero)

# 2. Sito
if (-not (Test-Path $SitePath)) { New-Item -ItemType Directory -Path $SitePath | Out-Null }
if (-not (Get-Website -Name $SiteName -ErrorAction SilentlyContinue)) {
    New-Website -Name $SiteName -PhysicalPath $SitePath -ApplicationPool $SiteName -Port $Port -HostHeader $HostName | Out-Null
}
# Avvia Neo insieme a IIS (serve la funzionalità "Inizializzazione applicazione" di IIS).
Set-ItemProperty "IIS:\Sites\$SiteName" -Name applicationDefaults.preloadEnabled -Value $true

# 3. Permessi: cartella App_Data (chiavi dei cookie) e logs scrivibili dal pool
foreach ($d in @("App_Data", "logs")) {
    $p = Join-Path $SitePath $d
    if (-not (Test-Path $p)) { New-Item -ItemType Directory -Path $p | Out-Null }
    icacls $p /grant "IIS AppPool\${SiteName}:(OI)(CI)M" | Out-Null
}

# 4. Database: login Windows per il pool e permessi sul DB (le tabelle le crea Neo al primo avvio)
$sql = @"
IF DB_ID('$Database') IS NULL CREATE DATABASE [$Database];
GO
USE [master];
IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = 'IIS APPPOOL\$SiteName')
    CREATE LOGIN [IIS APPPOOL\$SiteName] FROM WINDOWS;
GO
USE [$Database];
IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = 'IIS APPPOOL\$SiteName')
    CREATE USER [IIS APPPOOL\$SiteName] FOR LOGIN [IIS APPPOOL\$SiteName];
ALTER ROLE db_owner ADD MEMBER [IIS APPPOOL\$SiteName];
GO
"@
$tmp = New-TemporaryFile
Set-Content -Path $tmp -Value $sql
sqlcmd -S $SqlServer -E -i $tmp
Remove-Item $tmp

Write-Host "Fatto. Copia i file pubblicati in $SitePath e apri http://$(if ($HostName) { $HostName } else { 'localhost' }):$Port"
