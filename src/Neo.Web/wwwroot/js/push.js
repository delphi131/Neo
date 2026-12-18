// Neo · attivazione delle notifiche push (pagina Profilo).
(() => {
  const state = document.querySelector('[data-push-state]');
  if (!state) return;
  const btnOn = document.querySelector('[data-push-on]');
  const btnTest = document.querySelector('[data-push-test]');
  const btnOff = document.querySelector('[data-push-off]');
  const ua = navigator.userAgent;
  const isIOS = /iPhone|iPad|iPod/i.test(ua) || (/Macintosh/.test(ua) && navigator.maxTouchPoints > 1);
  const standalone = navigator.standalone === true || matchMedia('(display-mode: standalone)').matches;
  const supported = 'serviceWorker' in navigator && 'PushManager' in window && 'Notification' in window;
  const show = (el, on) => { if (el) el.hidden = !on; };
  const say = t => { state.textContent = t; };

  const keyBytes = b64 => {
    const pad = '='.repeat((4 - b64.length % 4) % 4);
    const raw = atob((b64 + pad).replace(/-/g, '+').replace(/_/g, '/'));
    return Uint8Array.from(raw, c => c.charCodeAt(0));
  };
  const post = async (url, body) => {
    const r = await fetch(url, { method: 'POST', credentials: 'same-origin', headers: { 'Content-Type': 'application/json' }, body: body ? JSON.stringify(body) : null });
    if (!r.ok) throw new Error('Errore ' + r.status);
    return r.json();
  };

  async function refresh() {
    show(btnOn, false); show(btnTest, false); show(btnOff, false);
    if (!supported) {
      say(isIOS && !standalone
        ? 'Prima installa Neo: in Safari tocca Condividi, poi "Aggiungi alla schermata Home". Apri Neo dalla nuova icona e torna qui.'
        : 'Questo browser non supporta le notifiche push.');
      return;
    }
    if (Notification.permission === 'denied') {
      say('Le notifiche sono bloccate. Riattivale in Impostazioni › Notifiche › Neo, poi torna qui.');
      return;
    }
    const reg = await navigator.serviceWorker.ready;
    const sub = await reg.pushManager.getSubscription();
    if (sub && Notification.permission === 'granted') {
      await post('/api/notifiche/iscrivi', sub.toJSON()).catch(() => {});
      say('Notifiche attive su questo dispositivo.');
      show(btnTest, true); show(btnOff, true);
    } else {
      say('Notifiche spente su questo dispositivo.');
      show(btnOn, true);
    }
  }

  btnOn && btnOn.addEventListener('click', async () => {
    btnOn.disabled = true;
    try {
      // Su iPhone il permesso va chiesto subito, dentro il tocco del pulsante.
      const perm = await Notification.requestPermission();
      if (perm !== 'granted') { await refresh(); return; }
      const reg = await navigator.serviceWorker.ready;
      const { publicKey } = await (await fetch('/api/notifiche/chiave', { credentials: 'same-origin' })).json();
      const sub = await reg.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: keyBytes(publicKey) });
      await post('/api/notifiche/iscrivi', sub.toJSON());
      await refresh();
    } catch (e) { say('Non sono riuscito ad attivarle: ' + e.message); }
    finally { btnOn.disabled = false; }
  });

  btnTest && btnTest.addEventListener('click', async () => {
    btnTest.disabled = true;
    try { const r = await post('/api/notifiche/prova'); say(r.sent ? 'Notifica di prova inviata: arriva tra pochi secondi.' : 'Nessun dispositivo ha ricevuto la prova.'); }
    catch (e) { say('Prova non riuscita: ' + e.message); }
    finally { btnTest.disabled = false; }
  });

  btnOff && btnOff.addEventListener('click', async () => {
    const reg = await navigator.serviceWorker.ready;
    const sub = await reg.pushManager.getSubscription();
    if (sub) { await post('/api/notifiche/disiscrivi', { endpoint: sub.endpoint }).catch(() => {}); await sub.unsubscribe(); }
    await refresh();
  });

  refresh().catch(e => say(e.message));
})();
