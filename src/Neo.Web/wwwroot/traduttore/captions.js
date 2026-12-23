// Neo · traduttore: trasforma i token di Soniox in battute con testo inglese e italiano.
(root => {
  // Un token originale apre una battuta nuova quando cambia chi parla, la lingua o dopo una pausa.
  // La traduzione arriva dopo, quindi torna alla battuta da cui proviene.
  function add(segs, t, field) {
    if (t.text === '<end>') { if (segs.length) segs[segs.length - 1].ended = true; return; }
    if (t.text === '<fin>') return;
    const translated = t.translation_status === 'translation';
    const lang = t.language === 'it' ? 'it' : t.language === 'en' ? 'en' : null;
    let s;
    if (translated) {
      const src = t.source_language || (lang === 'it' ? 'en' : 'it');
      for (let i = segs.length - 1; i >= 0 && !s; i--)
        if (segs[i].lang === src && (t.speaker == null || segs[i].speaker === t.speaker)) s = segs[i];
      if (!s) return;
      s[(src === 'en' ? 'it' : 'en') + field] += t.text;
      return;
    }
    s = segs[segs.length - 1];
    const l = lang || (s && s.lang) || 'en';
    const speaker = t.speaker ?? null;
    if (!s || s.ended || s.lang !== l || s.speaker !== speaker) {
      if (!t.text.trim()) return;
      s = { lang: l, speaker, at: Date.now(), ended: false, en: '', it: '', enDraft: '', itDraft: '' };
      segs.push(s);
    }
    s[l + field] += t.text;
  }

  class Captions {
    constructor(segs = []) { this.segs = segs; this.view = segs; }
    /** Applica una risposta: i token finali restano, gli altri sono una bozza che la risposta dopo sostituisce. */
    apply(tokens) {
      for (const t of tokens) if (t.is_final) add(this.segs, t, '');
      this.view = this.segs.map(s => ({ ...s }));
      for (const t of tokens) if (!t.is_final) add(this.view, t, 'Draft');
    }
    /** Connessione chiusa: quello che era in bozza diventa testo definitivo. */
    commit() {
      this.segs = this.view.map(s => ({ ...s, en: s.en + s.enDraft, it: s.it + s.itDraft, enDraft: '', itDraft: '', ended: true }));
      this.view = this.segs;
    }
    toText() {
      return this.view.map(s => {
        const time = new Date(s.at).toLocaleTimeString('it-IT', { hour: '2-digit', minute: '2-digit' });
        return `[${time}]${s.speaker ? ` Voce ${s.speaker}` : ''}\nEN: ${(s.en + s.enDraft).trim()}\nIT: ${(s.it + s.itDraft).trim()}\n`;
      }).join('\n');
    }
  }
  root.Captions = Captions;
})(globalThis);
