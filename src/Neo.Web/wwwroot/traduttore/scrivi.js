// Neo · traduttore scritto: scrivi in uno dei due riquadri e l'altro si aggiorna.
// Su PC traduce Chrome, sul dispositivo. Altrove, o se Chrome non riesce, traduce Azure tramite Neo.
(() => {
  const $ = id => document.getElementById(id);
  const box = { it: $('tx-it'), en: $('tx-en') }, status = $('tx-status');
  const azure = !!$('tr-app').dataset.testo, local = Motori.browser.supported;
  const other = { it: 'en', en: 'it' };
  const cache = new Map(), translators = {};
  let turn = 0, timer = 0, localFailed = false;
  const say = (m, bad = false) => { status.textContent = m; status.classList.toggle('bad', bad); };

  // La prima volta Chrome scarica il pacchetto della lingua: lo permette solo dopo un tocco o un tasto.
  const translator = from => translators[from] ??= Translator.create({
    sourceLanguage: from, targetLanguage: other[from],
    monitor: m => m.addEventListener('downloadprogress', e => { if (e.loaded < 1) say(`Scarico la lingua: ${Math.round(e.loaded * 100)}%`); }),
  }).catch(e => { delete translators[from]; throw e; });

  async function viaChrome(from, texts) {
    const t = await translator(from), out = [];
    for (const x of texts) out.push(await t.translate(x));
    return out;
  }
  async function viaAzure(from, texts) {
    const r = await fetch('/api/traduttore/testo', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ from, texts }) });
    if (r.redirected || r.status === 401) throw new Error('La sessione di Neo è scaduta: ricarica la pagina.');
    const b = await r.json();
    if (!r.ok) throw new Error(b.error);
    return b.texts;
  }
  async function translate(from, texts) {
    if (local && !localFailed) {
      try { return await viaChrome(from, texts); }
      catch (e) { if (!azure) throw new Error('Chrome non riesce a tradurre. Riprova o aggiungi la chiave Azure Translator nelle impostazioni.'); localFailed = true; }
    }
    if (!azure) throw new Error('Su questo dispositivo serve la chiave gratuita di Azure Translator: aggiungila nelle impostazioni.');
    return viaAzure(from, texts);
  }

  async function run(from) {
    const mine = ++turn, src = box[from].value, dst = box[other[from]];
    // Riga per riga: gli a capo restano e si ritraducono solo le righe cambiate.
    const rows = src.split('\n'), key = r => from + r.trim();
    const missing = [...new Set(rows.filter(r => r.trim() && !cache.has(key(r))).map(r => r.trim()))];
    try {
      if (missing.length) {
        const out = await translate(from, missing);
        if (cache.size > 2000) cache.clear();
        missing.forEach((r, i) => cache.set(from + r, out[i]));
      }
      if (mine !== turn) return;
      dst.value = rows.map(r => r.trim() ? cache.get(key(r)) ?? '' : '').join('\n');
      say(src.trim() ? 'Tradotto' : '');
    } catch (e) { if (mine === turn) say(e instanceof TypeError ? 'Connessione assente: riprovo appena scrivi.' : e.message, true); }
  }
  for (const lang of ['it', 'en']) {
    box[lang].oninput = () => {
      clearTimeout(timer);
      turn++;   // una risposta ancora in viaggio non deve più scrivere sopra
      if (!box[lang].value.trim()) { box[other[lang]].value = ''; return say(''); }
      timer = setTimeout(run, local && !localFailed ? 120 : 350, lang);
    };
  }
  document.querySelectorAll('[data-copy]').forEach(b => b.onclick = async () => {
    try { await navigator.clipboard.writeText(box[b.dataset.copy].value); say('Copiato'); } catch { say('Copia non riuscita.', true); }
  });
  $('tx-clear').onclick = () => { clearTimeout(timer); turn++; box.it.value = box.en.value = ''; say(''); box.it.focus(); };
})();
