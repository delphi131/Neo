namespace Neo.Web.Plan;

/// <summary>Come si esegue ogni esercizio: figura, istruzioni, errori, respirazione.</summary>
public record ExerciseInfo(string Key, string Name, string Figure, string[] HowTo, string[] Mistakes, string Breathing);

public static class ExerciseLibrary
{
    public static readonly IReadOnlyDictionary<string, ExerciseInfo> All = new[]
    {
        new ExerciseInfo("row", "Vogatore", "row",
            ["Cinghia sul punto più largo del piede.", "Spinta: prima gambe, poi busto leggermente indietro, infine braccia alla base del petto.", "Ritorno lento: prima braccia, poi busto avanti, solo alla fine pieghi le ginocchia.", "Spinta veloce, ritorno lento: conta \"uno\" spingendo e \"due-tre\" tornando."],
            ["Tirare con le braccia prima di spingere con le gambe.", "Schiena curva o busto che oscilla troppo.", "Gomiti larghi.", "Resistenza troppo alta: sopra il livello 10 diventa forza e carica la schiena."],
            "Espira durante la spinta, inspira durante il ritorno."),
        new ExerciseInfo("run", "Corsa", "run",
            ["Passo corto e frequente, appoggio sotto il bacino.", "Spalle rilassate, braccia a 90° che oscillano avanti-indietro.", "Sguardo avanti, busto alto e leggermente inclinato in avanti."],
            ["Partire troppo forte.", "Allungare il passo atterrando di tallone davanti al corpo.", "Correre le uscite facili col fiatone."],
            "Facile: devi poter parlare in frasi intere. Respira con naso e bocca, ritmo 3 passi inspiro, 3 espiro."),
        new ExerciseInfo("walk", "Camminata", "walk",
            ["Passo svelto, braccia che accompagnano.", "Serve a scaldarsi o a recuperare."],
            ["Fermarsi di colpo dopo uno sforzo."], "Respiro tranquillo."),
        new ExerciseInfo("plank", "Plank sugli avambracci", "plank",
            ["Gomiti sotto le spalle, avambracci paralleli.", "Corpo dritto da testa a talloni.", "Pancia dentro (ombelico verso la colonna), glutei stretti."],
            ["Sedere troppo alto o bacino che cede.", "Testa che cade: guarda il pavimento poco avanti alle mani.", "Trattenere il fiato."],
            "Respira lento e regolare, mai in apnea."),
        new ExerciseInfo("side", "Plank laterale", "side",
            ["Gomito sotto la spalla, piedi uno sopra l'altro (o sfalsati).", "Solleva l'anca: corpo in linea retta.", "Lavora i fianchi (obliqui)."],
            ["Anca che scende verso terra.", "Spalla che si avvicina all'orecchio."],
            "Respira regolarmente, espira forte se l'anca tende a scendere."),
        new ExerciseInfo("push", "Piegamenti", "push",
            ["Mani poco più larghe delle spalle, corpo dritto.", "Scendi fino a 5 cm dal pavimento, gomiti a 45° dal corpo.", "Se non riesci, appoggia le ginocchia mantenendo il busto dritto."],
            ["Bacino che cade o sedere in alto.", "Gomiti aperti a 90°.", "Mezze ripetizioni."],
            "Inspira scendendo, espira spingendo su."),
        new ExerciseInfo("wide", "Piegamenti larghi", "wide",
            ["Mani più larghe delle spalle: lavora di più il petto.", "Scendi controllato, petto verso terra."],
            ["Spalle che salgono verso le orecchie.", "Scendere troppo veloce."],
            "Inspira scendendo, espira spingendo su."),
        new ExerciseInfo("slowpush", "Piegamenti lenti", "push",
            ["3 secondi per scendere, 1 secondo per salire.", "Corpo rigido come un'asse."],
            ["Accelerare la discesa nelle ultime ripetizioni."],
            "Inspira nei 3 secondi di discesa, espira salendo."),
        new ExerciseInfo("climb", "Mountain climber", "climb",
            ["Posizione di piegamento a braccia tese.", "Porta un ginocchio verso il petto, poi l'altro, lenti e controllati.", "Bacino fermo e basso."],
            ["Sedere che sale.", "Andare troppo veloce perdendo la posizione."],
            "Espira quando il ginocchio arriva al petto."),
        new ExerciseInfo("taps", "Plank con tocco spalla", "taps",
            ["Plank a braccia tese, piedi un po' larghi.", "Tocca la spalla opposta con una mano, alterna.", "Il bacino non deve ruotare."],
            ["Bacino che oscilla da un lato all'altro."], "Respira a ogni tocco."),
        new ExerciseInfo("bridge", "Ponte glutei", "bridge",
            ["Supino, ginocchia piegate, piedi alla larghezza delle anche.", "Spingi con i talloni e alza il bacino fino a formare una linea spalle-ginocchia.", "Tieni 2 secondi in alto stringendo i glutei."],
            ["Inarcare la schiena invece di usare i glutei.", "Spingere con le punte."], "Espira salendo, inspira scendendo."),
        new ExerciseInfo("lunge", "Affondo indietro", "lunge",
            ["Fai un passo indietro e scendi finché entrambe le ginocchia sono a 90°.", "Il ginocchio davanti resta sopra la caviglia.", "Busto dritto, poi torna spingendo col piede davanti."],
            ["Ginocchio davanti che va verso l'interno.", "Busto inclinato in avanti."], "Inspira scendendo, espira risalendo."),
        new ExerciseInfo("dead", "Dead bug", "dead",
            ["Supino, braccia verso il soffitto, ginocchia a 90°.", "Allunga braccio e gamba opposti verso terra, senza toccare.", "Schiena incollata al pavimento."],
            ["Schiena che si stacca da terra.", "Movimento veloce."], "Espira lungo mentre allunghi."),
        new ExerciseInfo("bird", "Bird dog", "bird",
            ["A quattro zampe, mani sotto le spalle e ginocchia sotto le anche.", "Allunga braccio e gamba opposti fino all'orizzontale.", "Tieni 2 secondi, torna e cambia lato."],
            ["Ruotare il bacino.", "Inarcare la schiena alzando troppo la gamba."], "Espira mentre allunghi."),
        new ExerciseInfo("stretch", "Stretching", "stretch",
            ["Polpacci: mani al muro, gamba dietro tesa, tallone a terra, 30\" per lato.", "Flessori dell'anca: posizione di affondo col ginocchio a terra, spingi il bacino avanti, 30\" per lato.", "Femorali: seduto, gamba tesa, busto avanti a schiena dritta, 30\" per lato.", "Glutei: supino, caviglia sul ginocchio opposto, tira verso il petto, 30\" per lato."],
            ["Molleggiare.", "Allungare fino al dolore: deve essere una tensione sopportabile."], "Respira lento e profondo, a ogni espirazione rilassa un po' di più."),
        new ExerciseInfo("rest", "Recupero", "rest",
            ["Riprendi fiato, scuoti braccia e gambe.", "Bevi un sorso se ti serve."], [], "Respira profondamente dal naso."),
    }.ToDictionary(e => e.Key);

    public static ExerciseInfo Get(string key) => All.TryGetValue(key, out var e) ? e : All["rest"];
}
