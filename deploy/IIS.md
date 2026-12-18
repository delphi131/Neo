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
.\setup-iis.ps1 -SitePath "C:\iss-Site\neo" -HostName "neo.miodominio.it" -SqlServer "localhost\SQLEXPRESS"
```

Lo script crea l'application pool *Neo* (senza codice gestito), il sito, i permessi sulle cartelle e l'utente
`IIS APPPOOL\Neo` sul database. Poi copia il contenuto di `publish` in `C:\iss-Site\neo`.

## 4. Stringa di connessione

Crea `C:\iss-Site\neo\appsettings.Production.json` (non è nel repository):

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

## Aggiornare da GitHub con lo script

`deploy/publish.ps1` fa tutto da solo: scarica le novità da GitHub nella cartella del server, esegue i test,
compila, fa il backup del sito, copia la nuova versione nella cartella IIS e controlla che il sito risponda.
Se la nuova versione non parte, rimette da sola quella precedente.

**Prima volta**

1. Installa sul server **Git per Windows** e il **.NET 10 SDK** (oltre al Hosting Bundle).
2. Se il repository è privato, crea un token su GitHub → Settings → Developer settings → *Fine-grained tokens*,
   con accesso solo a `delphi131/Neo` e permesso *Contents: Read-only*. Salvalo in `C:\neo-publish\github-token.txt`
   (il file è letto solo dallo script e non finisce nella configurazione di git).
3. Copia `deploy\publish.ps1` e `deploy\publish.cmd` in `C:\neo-publish`. I percorsi sono già impostati:
   sorgenti in `C:\neo-src`, sito IIS in `C:\iss-Site\neo`. Se cambiano, modifica i valori in cima a `publish.ps1`.

**Ogni aggiornamento**

- Doppio clic su `C:\neo-publish\publish.cmd` (chiede i permessi di amministratore), oppure in PowerShell da amministratore:

```powershell
C:\neo-publish\publish.ps1            # pubblica solo se ci sono commit nuovi
C:\neo-publish\publish.ps1 -Force     # ripubblica comunque
C:\neo-publish\publish.ps1 -Rollback  # torna alla versione precedente
```

**Aggiornamento automatico**

```powershell
C:\neo-publish\publish.ps1 -InstallTask -EveryMinutes 30
```

Crea l'attività pianificata *Neo - aggiornamento*: ogni 30 minuti controlla GitHub e pubblica solo se trova commit nuovi.

**Cartelle usate**

| Cartella | Contenuto |
|---|---|
| `C:\neo-src` | copia del repository (viene riallineata a GitHub, non modificarla a mano) |
| `C:\neo-publish\build` | ultime compilazioni |
| `C:\neo-publish\backup` | ultimi 5 backup del sito |
| `C:\neo-publish\logs` | log di ogni pubblicazione |

Nel sito non vengono mai toccati `appsettings.Production.json`, `App_Data` (chiavi del login) e `logs`.
Il file `version.txt` nel sito dice quale commit è online.

## Problemi comuni

- **Errore 500.19**: manca il Hosting Bundle, installalo e fai `iisreset`.
- **Errore 500.30**: l'app non parte. Imposta `stdoutLogEnabled="true"` nel `web.config` e guarda la cartella `logs`. Di solito è la stringa di connessione o i permessi SQL dell'utente `IIS APPPOOL\Neo`.
- **Login perso dopo ogni riavvio**: la cartella `App_Data` non è scrivibile dal pool.
