// Omini stilizzati degli esercizi (stessi disegni della scheda grafica).
(function () {
  const S = 'var(--fig)';
  const pl = (l, op) => `<polyline points="${l.map(p => p.join(',')).join(' ')}" fill="none" stroke="${S}"${op ? ` stroke-opacity="${op}"` : ''} stroke-width="7" stroke-linecap="round" stroke-linejoin="round"/>`;
  const fig = (lines, head, extra = '', vb = '0 0 220 110') =>
    `<svg viewBox="${vb}" aria-hidden="true">${extra}${lines.map(l => pl(l)).join('')}<circle cx="${head[0]}" cy="${head[1]}" r="9" fill="${S}"/></svg>`;
  const ghost = lines => lines.map(l => pl(l, '.18')).join('');
  const floor = '<line x1="4" y1="98" x2="216" y2="98" stroke="var(--line)" stroke-width="3"/>';
  const rower = (hip, hand) => `<rect x="20" y="94" width="160" height="6" rx="3" fill="#5a534b"/><circle cx="192" cy="72" r="24" fill="#a3622f" stroke="#c8c2bb" stroke-width="4"/><rect x="${hip[0] - 14}" y="88" width="28" height="6" rx="2" fill="#2b2b2b"/><rect x="158" y="70" width="8" height="24" rx="2" fill="#2b2b2b"/><line x1="${hand[0]}" y1="${hand[1]}" x2="188" y2="70" stroke="#999" stroke-width="2"/>`;

  const rowFrames = [
    [[[[115, 84], [143, 54], [162, 86]], [[115, 84], [128, 44]], [[128, 44], [146, 52], [164, 60]]], [134, 30], [115, 84], [164, 60]],
    [[[[82, 84], [124, 64], [162, 86]], [[82, 84], [92, 42]], [[92, 42], [121, 51], [150, 60]]], [96, 28], [82, 84], [150, 60]],
    [[[[58, 84], [110, 80], [162, 86]], [[58, 84], [48, 42]], [[48, 42], [50, 66], [76, 62]]], [43, 28], [58, 84], [76, 62]],
    [[[[72, 84], [116, 78], [162, 86]], [[72, 84], [80, 42]], [[80, 42], [110, 52], [140, 62]]], [86, 28], [72, 84], [140, 62]],
  ].map(([l, h, hip, hand]) => fig(l, h, rower(hip, hand)));
  const rowNames = ['Presa', 'Spinta di gambe', 'Finale', 'Ritorno lento'];

  const runFrames = [
    fig([[[110, 60], [96, 78], [80, 96]], [[110, 60], [128, 76], [124, 96]], [[110, 60], [118, 22]], [[116, 30], [100, 44], [112, 54]], [[116, 30], [134, 40], [146, 30]]], [122, 12], floor),
    fig([[[110, 60], [124, 78], [138, 94]], [[110, 60], [100, 78], [84, 86]], [[110, 60], [118, 22]], [[116, 30], [134, 44], [140, 56]], [[116, 30], [100, 40], [96, 28]]], [122, 12], floor),
  ];
  const walk = fig([[[110, 60], [100, 96]], [[110, 60], [122, 96]], [[110, 60], [112, 22]], [[112, 30], [102, 50]], [[112, 30], [124, 50]]], [114, 12], floor);

  const F = {
    plank: fig([[[188, 92], [150, 86], [112, 78], [52, 68]], [[52, 68], [50, 92], [80, 92]]], [36, 62], floor),
    side: fig([[[190, 92], [60, 48]], [[60, 48], [60, 92], [84, 92]], [[60, 48], [60, 12]]], [44, 40], floor),
    push: fig([[[188, 92], [120, 70], [56, 50]], [[56, 50], [56, 72], [56, 92]]], [40, 42], floor + ghost([[[188, 92], [120, 84], [56, 80]], [[56, 80], [78, 70], [56, 92]]])),
    wide: fig([[[80, 56], [140, 56]], [[80, 56], [62, 72], [46, 92]], [[140, 56], [158, 72], [174, 92]], [[110, 56], [110, 84]]], [110, 40], floor),
    bridge: fig([[[40, 90], [104, 60], [144, 52], [160, 92]], [[40, 90], [92, 92]]], [24, 86], floor),
    lunge: fig([[[120, 62], [80, 62], [80, 92]], [[120, 62], [142, 90], [172, 92]], [[120, 62], [120, 24]], [[120, 24], [112, 44], [120, 58]]], [120, 12], floor),
    dead: fig([[[50, 88], [120, 88]], [[50, 88], [50, 40]], [[50, 88], [14, 74]], [[120, 88], [120, 56], [152, 56]], [[120, 88], [188, 78]]], [34, 86], floor),
    bird: fig([[[60, 60], [130, 60]], [[60, 60], [60, 92]], [[60, 60], [16, 54]], [[130, 60], [130, 92], [160, 92]], [[130, 60], [196, 56]]], [44, 52], floor),
    climb: fig([[[188, 92], [120, 68], [56, 50]], [[56, 50], [56, 92]], [[120, 68], [88, 76], [100, 92]]], [40, 42], floor),
    taps: fig([[[188, 92], [120, 68], [56, 50]], [[56, 50], [56, 92]], [[56, 50], [74, 64], [60, 48]]], [40, 42], floor),
    stretch: fig([[[70, 92], [110, 60]], [[110, 60], [150, 92], [180, 92]], [[110, 60], [108, 24]], [[108, 30], [80, 14]]], [108, 12], floor),
    rest: fig([[[110, 60], [100, 96]], [[110, 60], [120, 96]], [[110, 60], [110, 24]], [[110, 32], [96, 56]], [[110, 32], [124, 56]]], [110, 12], floor),
    walk, run: runFrames[0], row: rowFrames[1],
  };
  F.slowpush = F.push;

  window.NeoFig = {
    svg: key => F[key] || F.rest,
    rowFrames, rowNames, runFrames,
    // Anima l'omino nel contenitore: il vogatore segue i colpi al minuto.
    animate(el, key, spm) {
      if (el._t) clearInterval(el._t);
      let frames = key === 'row' ? rowFrames : key === 'run' ? runFrames : null;
      if (!frames) { el.innerHTML = this.svg(key); return; }
      let i = 0;
      const stroke = 60000 / (spm || 22);
      const delays = key === 'row' ? [stroke * .12, stroke * .18, stroke * .25, stroke * .45] : [350, 350];
      const step = () => { el.innerHTML = frames[i]; const d = delays[i]; i = (i + 1) % frames.length; el._t = setTimeout(step, d); };
      step();
    },
    stop(el) { if (el._t) clearTimeout(el._t); },
    // Riempie tutti gli elementi con data-fig.
    fill(root) {
      (root || document).querySelectorAll('[data-fig]').forEach(e => { e.innerHTML = this.svg(e.dataset.fig); });
      (root || document).querySelectorAll('[data-rowtech]').forEach(e => {
        e.innerHTML = rowFrames.map((f, k) => `<div><div class="fig">${f}</div><b>${k + 1} · ${rowNames[k]}</b></div>`).join('');
      });
    },
  };
  document.addEventListener('DOMContentLoaded', () => window.NeoFig.fill());
})();
