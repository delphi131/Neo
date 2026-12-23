# Neo

Web app personale per la preparazione alla **Maratona di Roma** (14 marzo 2027): vogatore Merach, corsa,
calisthenics serale e alimentazione in deficit calorico, giorno per giorno.

**Stack:** ASP.NET Core 10 (Razor Pages) · Entity Framework Core · SQL Server · IIS.

## Cosa fa

- **Oggi**: la giornata in ordine di orario. Pasti con alimenti e grammi, acqua (quanto e come bere),
  allenamenti, pesata del lunedì e giovedì, check della sera. Un tocco per segnare mangiato, bevuto o fatto.
- **Allenamento guidato**: fase per fase con timer, livello di resistenza (1–16) e colpi al minuto per il vogatore,
  omino animato, istruzioni ed errori da evitare per ogni esercizio (plank, piegamenti, ponte…), voce in italiano,
  bip e vibrazione ai cambi, promemoria per bere, schermo sempre acceso.
- **Resoconto** dopo ogni voce (durata, fasi fatte, fatica, sensazioni, dati del Watch, cosa fare adesso),
  della giornata, della settimana e andamento del peso.
- **Calendario** delle 13 settimane, con fasi di base, costruzione, scarico e gara.
- **Apple Watch**: riceve allenamenti, battito, calorie, km, peso e passi (Comandi rapidi di iOS o app Health Auto Export),
  li collega all'attività prevista e crea il resoconto da solo. Dal Watch puoi vedere il programma di oggi e segnare l'acqua.
- **Traduttore call** (`/traduttore`): trascrive in inglese e traduce in italiano, in tempo reale, quello che si dice in una call Zoom.
  Su PC (Chrome o Edge) prende l'audio dal computer, su iPhone ascolta dal microfono. Usa [Soniox](https://soniox.com): la chiave
  si inserisce nella pagina e resta cifrata in `App_Data`.

## Provare in locale

Senza SQL Server (usa SQLite):

```bash
cd src/Neo.Web
dotnet run --environment Development
```

Con SQL Server: imposta `ConnectionStrings:Neo` in `appsettings.json` e avvia senza `--environment Development`.

Test: `dotnet test`.

## Pubblicare su IIS

Vedi [deploy/IIS.md](deploy/IIS.md).

## Struttura

| Cartella | Contenuto |
|---|---|
| `src/Neo.Web/Plan` | Il piano: settimane, sedute, menu, valori nutrizionali, libreria esercizi |
| `src/Neo.Web/Data` | Entità e migrazioni SQL Server |
| `src/Neo.Web/Services` | Resoconti, ricezione dati Apple Watch, orologio (fuso Europe/Rome) |
| `src/Neo.Web/Api` | API per l'app e per il Watch (`/api/watch/*`, protette da chiave) |
| `src/Neo.Web/Pages` | Pagine: oggi, calendario, allenamento guidato, resoconti, Watch, profilo |
| `src/Neo.Web/Pages/Translator`, `wwwroot/traduttore` | Traduttore simultaneo delle call |
| `deploy` | Guida IIS, script PowerShell, script SQL |

> Il piano è indicativo e non sostituisce il parere di un medico: a 46 anni, prima di preparare una maratona,
> è bene fare una visita medico-sportiva.
