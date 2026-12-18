// Azioni rapide nella pagina del giorno.
async function neoPost(url, body) {
  const r = await fetch(url, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: body ? JSON.stringify(body) : null, credentials: 'same-origin' });
  if (!r.ok) throw new Error('Errore ' + r.status);
  return r.json();
}
document.addEventListener('click', async e => {
  const q = e.target.closest('[data-quick]');
  if (q) {
    e.preventDefault();
    q.disabled = true;
    try { await neoPost(`/api/voci/${q.dataset.id}/stato/${q.dataset.quick}`); location.reload(); }
    catch (err) { alert(err.message); q.disabled = false; }
  }
  const w = e.target.closest('[data-water]');
  if (w) {
    e.preventDefault();
    try {
      const r = await neoPost(`/api/giorni/${w.dataset.date}/acqua/${w.dataset.water}`);
      document.querySelectorAll('[data-water-total]').forEach(x => x.textContent = (r.total / 1000).toLocaleString('it-IT', { minimumFractionDigits: 1, maximumFractionDigits: 2 }));
      document.querySelectorAll('[data-water-bar]').forEach(x => x.style.width = Math.min(100, 100 * r.total / r.target) + '%');
    } catch (err) { alert(err.message); }
  }
});
// Evidenzia la prossima voce di oggi.
document.addEventListener('DOMContentLoaded', () => {
  const now = document.querySelector('.it.now');
  if (now && !sessionStorage.getItem('neo-scrolled-' + location.pathname)) {
    now.scrollIntoView({ block: 'center' });
    sessionStorage.setItem('neo-scrolled-' + location.pathname, '1');
  }
});
// Service worker: serve per installare Neo come app e ricevere le notifiche.
if ('serviceWorker' in navigator) {
  window.addEventListener('load', () => navigator.serviceWorker.register('/sw.js', { scope: '/' }).catch(() => {}));
}
