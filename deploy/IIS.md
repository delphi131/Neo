# Pubblicare Neo su IIS con SQL Server

## 1. Sul server (una volta sola)

1. Attiva **IIS** (Pannello di controllo → Programmi → Attiva funzionalità di Windows → Internet Information Services).
2. Installa il **.NET 10 Hosting Bundle** da https://dotnet.microsoft.com/download/dotnet/10.0 (sezione *ASP.NET Core Runtime → Hosting Bundle*), poi riavvia IIS con `iisreset`.
3. Installa o usa un **SQL Server** (anche Express va benissimo) e gli strumenti `sqlcmd`.

## 2. Pubblicare l'app

Dal PC di sviluppo, nella cartella del repository:

```powershell
dotnet publish src/Neo.Web -c Release -o publish
```

La cartella `publish` contiene già il `web.config` per IIS (modulo ASP.NET Core, hosting in-process).

## 3. Creare sito, pool e database

Copia `deploy/setup-iis.ps1` sul server ed eseguilo in PowerShell **come Amministratore**:

```powershell
.\setup-iis.ps1 -SitePath "C:\inetpub\neo" -HostName "neo.miodominio.it" -SqlServer "localhost\SQLEXPRESS"
```

Lo script crea l'application pool *Neo* (senza codice gestito), il sito, i permessi sulle cartelle e l'utente
`IIS APPPOOL\Neo` sul database. Poi copia il contenuto di `publish` in `C:\inetpub\neo`.

## 4. Stringa di connessione

Crea `C:\inetpub\neo\appsettings.Production.json` (non è nel repository):

```json
{
  "ConnectionStrings": {
    "Neo": "Server=localhost\\SQLEXPRESS;Database=Neo;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true"
  },
  "Neo": { "RaceDate": "2027-03-14", "TimeZone": "Europe/Rome" }
}
```

Con un utente SQL invece dell'autenticazione Windows: `Server=...;Database=Neo;User Id=neo;Password=...;TrustServerCertificate=True`.

Al primo avvio Neo crea da solo le tabelle (migrazioni EF Core) e genera il piano fino alla gara.
Se preferisci creare le tabelle a mano, c'è lo script `deploy/database.sql` (idempotente).

## 5. Primo accesso

Apri il sito: ti chiede nome e password. Poi in **Profilo** controlla peso, obiettivo e data della gara.

## 6. HTTPS e Apple Watch

L'iPhone deve raggiungere Neo anche fuori casa per mandare i dati del Watch:

- dai al server un nome pubblico (dominio o DNS dinamico) e apri la porta 443 sul router;
- installa un certificato gratuito Let's Encrypt con **win-acme** (https://www.win-acme.com), che configura il binding HTTPS in IIS e lo rinnova da solo;
- in alternativa, senza esporre il server: VPN come Tailscale sull'iPhone e sul server.

Poi apri la pagina **Watch** di Neo: trovi indirizzo, chiave e i passaggi per i Comandi rapidi o Health Auto Export.

## Aggiornare

`dotnet publish` di nuovo, poi copia i file nel sito. Per evitare file bloccati, metti prima nella cartella del sito
un file `app_offline.htm` e cancellalo dopo la copia. Le migrazioni del database partono da sole al riavvio.

## Problemi comuni

- **Errore 500.19**: manca il Hosting Bundle, installalo e fai `iisreset`.
- **Errore 500.30**: l'app non parte. Imposta `stdoutLogEnabled="true"` nel `web.config` e guarda la cartella `logs`. Di solito è la stringa di connessione o i permessi SQL dell'utente `IIS APPPOOL\Neo`.
- **Login perso dopo ogni riavvio**: la cartella `App_Data` non è scrivibile dal pool.
