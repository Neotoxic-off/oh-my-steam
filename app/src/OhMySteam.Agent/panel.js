// oh-my-steam settings panel. Runs in SharedJSContext and mounts into the main Steam window a tab
// in the top bar (next to the profile) plus a settings overlay — theme picker and manifest-driven
// options — in a context we control, not Steam's isolated native Settings window. CSS only.
(() => {
  const PANEL = 'oms-panel', BTN = 'oms-gear', STYLE = 'oms-panel-style', OPT = 'oms-option-style';
  const mgr = window.g_PopupManager;
  const main = mgr && (mgr.GetExistingPopup ? mgr.GetExistingPopup('SP Desktop_uid0') : null);
  const doc = main && main.m_popup && main.m_popup.document;
  if (!doc) return JSON.stringify({ error: 'no main window' });

  const themes = [
    { id: 'onyx', name: 'Onyx', colors: ['#0a0a0a', '#252525', '#26bbff'] },
    { id: 'nord', name: 'Nord', colors: ['#2e3440', '#434c5e', '#88c0d0'] },
    { id: 'dracula', name: 'Dracula', colors: ['#282a36', '#44475a', '#bd93f9'] },
    { id: 'gruvbox', name: 'Gruvbox', colors: ['#282828', '#3c3836', '#fabd2f'] },
    { id: 'solarized-light', name: 'Solarized', colors: ['#fdf6e3', '#eee8d5', '#268bd2'] },
    { id: 'high-contrast', name: 'Contrast', colors: ['#000000', '#242424', '#ffd400'] },
  ];
  // Options come from the active theme's options.json; the agent substitutes this array.
  const options = window.__ohMySteamOptions || [
    { id: 'accent', label: 'Accent colour', type: 'color', variable: '--oms-accent', default: '#26bbff' },
    { id: 'rounded', label: 'Rounded corners', type: 'toggle', default: 'on',
      css: ':root{--oms-radius-small:8px;--oms-radius:12px;--oms-radius-large:16px}' },
  ];

  const css = `
    #${PANEL}{position:fixed;inset:0;z-index:99999;background:rgba(0,0,0,.55);display:none;
      font-family:"Segoe UI Variable Text","Segoe UI",sans-serif}
    #${PANEL}.open{display:flex;align-items:center;justify-content:center}
    #${PANEL} .card{width:620px;max-height:80vh;overflow:auto;background:#15181d;color:#eef2f7;
      border:1px solid #2a313b;border-radius:16px;padding:26px 28px;box-shadow:0 24px 60px rgba(0,0,0,.6)}
    #${PANEL} h2{font-size:20px;margin:0 0 4px}
    #${PANEL} .sub{color:#9aa7b4;font-size:13px;margin:0 0 20px}
    #${PANEL} .sect{font-size:12px;letter-spacing:.1em;text-transform:uppercase;color:#8a93a0;margin:18px 0 10px}
    #${PANEL} .themes{display:grid;grid-template-columns:repeat(3,1fr);gap:10px}
    #${PANEL} .th{border:1px solid #2a313b;border-radius:12px;overflow:hidden;cursor:pointer;background:#1b2028}
    #${PANEL} .th.active{border-color:#26bbff;box-shadow:0 0 0 1px #26bbff}
    #${PANEL} .th .sw{height:40px;display:flex}
    #${PANEL} .th .sw i{flex:1}
    #${PANEL} .th .nm{display:block;padding:7px 10px;font-size:12px;font-weight:600}
    #${PANEL} .opt{display:flex;align-items:center;gap:12px;padding:10px 0;border-bottom:1px solid #222934}
    #${PANEL} .opt label{flex:1;font-size:14px}
    #${PANEL} .row{display:flex;gap:10px;margin-top:20px}
    #${PANEL} button.act{border:1px solid #2a313b;background:#1b2028;color:#eef2f7;border-radius:9px;
      padding:9px 16px;font-size:13px;font-weight:600;cursor:pointer}
    #${PANEL} button.act.primary{background:#26bbff;color:#001018;border-color:transparent}
    #${BTN}.oms-pill{position:fixed;top:5px;right:232px;z-index:99998;-webkit-app-region:no-drag;
      display:flex;align-items:center;gap:7px;height:30px;padding:0 13px;border-radius:999px;
      background:#1b2028;color:#dfe6ee;border:1px solid #2a313b;font-size:13px;font-weight:600;cursor:pointer}
    #${BTN}.oms-pill:hover{background:#232a33;border-color:#3a434f}
    #${BTN}.oms-pill i{width:9px;height:9px;border-radius:50%;background:#26bbff}
  `;
  let style = doc.getElementById(STYLE);
  if (!style) { style = doc.createElement('style'); style.id = STYLE; doc.head.appendChild(style); }
  style.textContent = css;

  const apply = (id, value) => {
    let s = doc.getElementById(OPT);
    if (!s) { s = doc.createElement('style'); s.id = OPT; doc.head.appendChild(s); }
    const opt = options.find((o) => o.id === id);
    if (!opt) return;
    const parts = new Map(JSON.parse(s.dataset.state || '[]'));
    if (opt.type === 'color') parts.set(id, `:root{${opt.variable}:${value} !important}`);
    else if (opt.type === 'toggle') { if (value === 'on') parts.set(id, opt.css); else parts.delete(id); }
    s.dataset.state = JSON.stringify([...parts]);
    s.textContent = [...parts.values()].join('\n');
  };

  // Ask the agent to apply or install a theme. The agent exposes the binding; absent it, this is a no-op.
  const command = (op, id) => { if (typeof window.ohMySteam === 'function') window.ohMySteam(JSON.stringify({ op, id })); };

  const themeHtml = themes.map((t) => `<div class="th" data-id="${t.id}">
    <div class="sw">${t.colors.map((c) => `<i style="background:${c}"></i>`).join('')}</div>
    <span class="nm">${t.name}</span></div>`).join('');
  const optHtml = options.map((o) => o.type === 'color'
    ? `<div class="opt"><label>${o.label}</label><input type="color" data-opt="${o.id}" value="${o.default}"></div>`
    : `<div class="opt"><label>${o.label}</label><input type="checkbox" data-opt="${o.id}" ${o.default === 'on' ? 'checked' : ''}></div>`).join('');

  let panel = doc.getElementById(PANEL);
  if (!panel) { panel = doc.createElement('div'); panel.id = PANEL; doc.body.appendChild(panel); }
  panel.innerHTML = `<div class="card">
    <h2>oh-my-steam</h2><p class="sub">Theme the Steam client. Changes apply live.</p>
    <div class="sect">Theme</div><div class="themes">${themeHtml}</div>
    <div class="sect">Options</div>${optHtml}
    <div class="row"><button class="act primary" data-a="close">Done</button>
      <button class="act" data-a="restore">Restore stock Steam</button></div>
  </div>`;

  panel.onclick = (e) => {
    const th = e.target.closest('.th');
    if (th) {
      panel.querySelectorAll('.th').forEach((x) => x.classList.toggle('active', x === th));
      command('apply', th.dataset.id);
      return;
    }
    const a = e.target.closest('[data-a]');
    if (a && a.dataset.a === 'close') panel.classList.remove('open');
    if (a && a.dataset.a === 'restore') command('off', null);
    if (e.target === panel) panel.classList.remove('open');
  };
  panel.oninput = (e) => {
    const t = e.target;
    if (t.dataset.opt) apply(t.dataset.opt, t.type === 'checkbox' ? (t.checked ? 'on' : 'off') : t.value);
  };

  const open = (e) => { if (e) { e.preventDefault(); e.stopPropagation(); } panel.classList.add('open'); };

  // Find the main nav strip (the tightest element that holds the Store/Library/Community tabs) and
  // the tab element to clone, so our entry looks native. Returns null if the nav is not present.
  const findNav = () => {
    const labels = ['Store', 'Library', 'Community'];
    const leaves = [...doc.querySelectorAll('*')]
      .filter((e) => e.children.length === 0 && labels.includes((e.textContent || '').trim()));
    if (leaves.length < 2) return null;
    for (let anc = leaves[0].parentElement; anc; anc = anc.parentElement) {
      if (!leaves.every((l) => anc.contains(l))) continue;
      let tab = leaves[0];
      while (tab.parentElement && tab.parentElement !== anc) tab = tab.parentElement;
      return { strip: anc, tab };
    }
    return null;
  };

  const relabel = (el) => {
    if (el.children.length === 0) { el.textContent = 'oh-my-steam'; return true; }
    for (const child of el.children) if (relabel(child)) return true;
    return false;
  };

  const mountTab = () => {
    if (doc.getElementById(BTN)) return true;
    const nav = findNav();
    if (!nav) return false;
    const clone = nav.tab.cloneNode(true);
    clone.id = BTN;
    clone.classList.remove('active');
    clone.removeAttribute('href');
    relabel(clone);
    nav.strip.appendChild(clone);
    return true;
  };

  // Open on a capturing click anywhere inside our trigger. Steam's nav tabs route clicks through
  // React handlers on nested elements, so a plain onclick on the clone can be swallowed; a document
  // capture handler fires first, whatever child the click lands on, and we stop Steam from routing.
  if (!doc.__ohMySteamClick) {
    doc.__ohMySteamClick = true;
    doc.addEventListener('click', (e) => {
      const hit = e.target && e.target.closest && e.target.closest('#' + BTN);
      if (hit) { e.preventDefault(); e.stopPropagation(); open(); }
    }, true);
  }

  const Observer = (main.m_popup && main.m_popup.MutationObserver) || window.MutationObserver;
  const watchStrip = () => {
    const nav = findNav();
    // React may rebuild the nav and drop our tab; put it back when it does.
    if (nav && Observer) {
      new Observer(() => { if (!doc.getElementById(BTN)) mountTab(); }).observe(nav.strip, { childList: true });
    }
  };
  const mountPill = () => {
    let pill = doc.getElementById(BTN);
    if (!pill) { pill = doc.createElement('button'); pill.id = BTN; doc.body.appendChild(pill); }
    pill.className = 'oms-pill';
    pill.innerHTML = '<i></i>oh-my-steam';
    pill.title = 'oh-my-steam themes';
  };

  let mode;
  if (mountTab()) {
    mode = 'tab';
    watchStrip();
  } else {
    // The nav often has not rendered yet when we first run; show a pill now and upgrade it to a real
    // tab as soon as the nav appears. The pill and the tab share the same id, so the click handler
    // above covers both.
    mode = 'pill';
    mountPill();
    if (!doc.__ohMySteamUpgrade) {
      doc.__ohMySteamUpgrade = true;
      let tries = 0;
      const timer = setInterval(() => {
        tries += 1;
        const current = doc.getElementById(BTN);
        if (findNav() && (!current || current.className === 'oms-pill')) {
          if (current) current.remove();
          if (mountTab()) { watchStrip(); clearInterval(timer); }
        }
        if (tries > 60) clearInterval(timer);
      }, 500);
    }
  }

  return JSON.stringify({ ok: true, themes: themes.length, options: options.length, trigger: mode });
})()
