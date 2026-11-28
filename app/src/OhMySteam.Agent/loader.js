// oh-my-steam loader. Runs in Steam's SharedJSContext with the theme CSS as its argument.
// It resolves {{Name}} / {{Anchor/Name}} class tokens from Steam's webpack modules (so themes
// survive Steam's hashed class-name churn), injects the CSS into every open window, and re-injects
// into windows created later. CSS only; no theme code ever runs.
(themeCss) => {
  const STYLE_ID = 'oh-my-steam';
  const TOKEN = /\{\{([A-Za-z0-9_-]+)(?:\/([A-Za-z0-9_-]+))?\}\}/g;
  const HASHED = /^_?[A-Za-z0-9_-]{18,}/;

  const buildModuleIndex = () => {
    const chunkKey = Object.keys(window).find((key) => key.startsWith('webpackChunk'));
    let require;
    window[chunkKey].push([[Symbol('oh-my-steam')], {}, (r) => { require = r; }]);
    const byKey = new Map();
    for (const id of Object.keys(require.m)) {
      let exports;
      try { exports = require(id); } catch (error) { continue; }
      if (!exports || typeof exports !== 'object') continue;
      const entries = Object.entries(exports);
      if (entries.length < 2 || !entries.every(([, value]) => typeof value === 'string')) continue;
      if (!entries.some(([, value]) => HASHED.test(value))) continue;
      for (const [key] of entries) {
        if (!byKey.has(key)) byKey.set(key, []);
        byKey.get(key).push(exports);
      }
    }
    return byKey;
  };

  const state = window.__ohMySteam || (window.__ohMySteam = { index: buildModuleIndex(), css: '', hooked: false });

  const resolveToken = (anchor, name) => {
    const candidates = (state.index.get(name) || []).filter((module) => !anchor || anchor === name || anchor in module);
    const values = [...new Set(candidates.map((module) => module[name]))];
    if (values.length !== 1) return { error: values.length === 0 ? 'missing' : 'ambiguous x' + values.length };
    return { selector: values[0].split(' ').map((cls) => '.' + CSS.escape(cls)).join('') };
  };

  const problems = [];
  const resolvedCss = themeCss.replace(/\/\*[\s\S]*?\*\//g, '').replace(TOKEN, (match, first, second) => {
    const [anchor, name] = second ? [first, second] : [null, first];
    const result = resolveToken(anchor, name);
    if (result.error) {
      problems.push(match + ' ' + result.error);
      return '.oh-my-steam-unresolved';
    }
    return result.selector;
  });
  state.css = resolvedCss;

  const applyTo = (doc) => {
    if (!doc || !doc.documentElement) return;
    let style = doc.getElementById(STYLE_ID);
    if (!style) {
      style = doc.createElement('style');
      style.id = STYLE_ID;
      (doc.head || doc.documentElement).appendChild(style);
    }
    style.textContent = state.css;
  };
  const applyToPopup = (popup) => applyTo(popup.m_popup && popup.m_popup.document);

  let applied = 0;
  for (const popup of g_PopupManager.GetPopups()) { applyToPopup(popup); applied++; }
  if (!state.hooked) {
    // The popup window is not attached yet when the callback fires, so apply again once it renders.
    g_PopupManager.AddPopupCreatedCallback((popup) => {
      applyToPopup(popup);
      requestAnimationFrame(() => applyToPopup(popup));
      setTimeout(() => applyToPopup(popup), 500);
    });
    state.hooked = true;
  }
  const leftover = resolvedCss.match(/\{\{[^}]*\}\}/g) || [];
  return JSON.stringify({ applied, problems: problems.concat(leftover.map((token) => token + ' invalid token')) });
}
