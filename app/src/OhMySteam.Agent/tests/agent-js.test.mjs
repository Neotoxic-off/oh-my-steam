// Offline tests for the injected agent scripts (loader.js, panel.js, web.css injector).
// They run in plain Node against a hand-built fake DOM, webpack registry and g_PopupManager, so the
// theming logic — token resolution, every popup/submenu getting the <style>, re-application after a
// reload or DOM churn, the panel tab — is verified without restarting Steam. Run: node agent-js.test.mjs
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { dirname, join } from 'node:path';

const HERE = dirname(fileURLToPath(import.meta.url));
const AGENT = join(HERE, '..');
let failures = 0;
const check = (name, condition) => {
  if (condition) { console.log(`  ok   ${name}`); } else { console.log(`  FAIL ${name}`); failures++; }
};

// ---- Fake DOM --------------------------------------------------------------
class FakeClassList {
  constructor() { this.set = new Set(); }
  add(c) { this.set.add(c); }
  remove(c) { this.set.delete(c); }
  toggle(c, on) { if (on) this.set.add(c); else this.set.delete(c); }
  contains(c) { return this.set.has(c); }
}
class FakeElement {
  constructor(tag) {
    this.tag = tag; this.id = ''; this.textContent = ''; this.innerHTML = '';
    this.title = ''; this.className = ''; this.dataset = {}; this.style = {};
    this.children = []; this.classList = new FakeClassList(); this.onclick = null; this.oninput = null;
  }
  appendChild(node) { this.children.push(node); if (this.ownerDoc) this.ownerDoc.register(node); return node; }
  setAttribute(k, v) { this[k] = v; }
  addEventListener() {}
  querySelectorAll() { return []; }
  closest() { return null; }
}
class FakeDocument {
  constructor() {
    this.byId = new Map();
    this.documentElement = this._make('html');
    this.head = this._make('head');
    this.body = this._make('body');
    this.observers = [];
  }
  _make(tag) { const e = new FakeElement(tag); e.ownerDoc = this; return e; }
  register(node) { if (node.id) this.byId.set(node.id, node); }
  createElement(tag) { return this._make(tag); }
  getElementById(id) { return this.byId.get(id) || null; }
}
class FakeMutationObserver {
  constructor(cb) { this.cb = cb; }
  observe(target) { if (target.ownerDoc) target.ownerDoc.observers.push(this); }
}
class FakeWindow {
  constructor(doc) { this.document = doc; this.MutationObserver = FakeMutationObserver; this.loadHandlers = []; }
  addEventListener(type, fn) { if (type === 'load') this.loadHandlers.push(fn); }
}

// ---- Fake Steam webpack + popup manager ------------------------------------
function makeWebpack() {
  const modules = {
    1: { SectionHeader: 'SectionHeader_2f8aa9bc44d0e1f2aa', LabelText: 'LabelText_71bcc0ad9e44ffaa10' },
    2: { Frame: 'Frame_a19de8c4477b0912ff', Body: 'Body_0099aa8cc71de2f4ab' },
    3: { Short: 'a', Also: 'b' }, // not hashed -> ignored
  };
  const require = (id) => modules[id];
  require.m = modules;
  return { push: (entry) => { entry[2](require); } };
}
function popup(name) {
  const doc = new FakeDocument();
  const win = new FakeWindow(doc);
  return { m_strName: name, m_popup: win, _doc: doc, _win: win };
}
function makePopupManager(popups) {
  const callbacks = [];
  return {
    GetPopups: () => popups,
    GetExistingPopup: (name) => popups.find((p) => p.m_strName === name) || null,
    AddPopupCreatedCallback: (cb) => callbacks.push(cb),
    _fire: (p) => callbacks.forEach((cb) => cb(p)),
  };
}

function installGlobals(popups) {
  const mgr = makePopupManager(popups);
  globalThis.window = { webpackChunksteamui: makeWebpack(), g_PopupManager: mgr };
  globalThis.g_PopupManager = mgr;
  globalThis.CSS = { escape: (s) => s };
  globalThis.requestAnimationFrame = (fn) => fn();
  return mgr;
}
const loadScript = (file) => (0, eval)(readFileSync(join(AGENT, file), 'utf8'));
const styleOf = (p) => p._doc.getElementById('oh-my-steam');

// ---- loader.js -------------------------------------------------------------
console.log('loader.js');
{
  const popups = [popup('SP Desktop_uid0'), popup('contextmenu_1_uid0'), popup('contextmenu_2_uid0')];
  const mgr = installGlobals(popups);
  const loader = loadScript('loader.js');
  const themeCss = '{{SectionHeader/SectionHeader}}, {{Frame/Body}} { color: red }\n{{Nope/Missing}} { x: 1 }';
  const out = JSON.parse(loader(themeCss));

  check('every open popup (incl. submenus) gets the style', popups.every((p) => styleOf(p)));
  check('resolved selector replaces the token', styleOf(popups[0]).textContent.includes('.SectionHeader_2f8aa9bc44d0e1f2aa'));
  check('no raw {{token}} left in output', !styleOf(popups[0]).textContent.includes('{{'));
  check('unresolved token is reported as a problem', out.problems.some((p) => p.includes('Missing')));
  check('reports the popups it themed', out.names.includes('SP Desktop_uid0') && out.applied === 3);

  // A window reloads its document: the load handler must re-apply.
  const main = popups[0];
  main._doc.byId.delete('oh-my-steam');
  main._win.loadHandlers.forEach((fn) => fn());
  check('re-applies when the window reloads (load event)', !!styleOf(main));

  // Steam rebuilds the DOM and drops our <style>: the observer must put it back.
  main._doc.byId.delete('oh-my-steam');
  main._doc.observers.forEach((o) => o.cb());
  check('re-applies when the <style> is removed (observer)', !!styleOf(main));

  // A new submenu opens later.
  const later = popup('contextmenu_3_uid0');
  mgr._fire(later);
  check('themes a submenu created later (popup callback)', !!styleOf(later));
}

// ---- panel.js --------------------------------------------------------------
console.log('panel.js');
{
  const popups = [popup('SP Desktop_uid0')];
  installGlobals(popups);
  // panel.js is a self-invoking expression: evaluating the file runs it and yields its result.
  const out = JSON.parse(loadScript('panel.js'));
  const doc = popups[0]._doc;

  check('panel reports ok', out.ok === true);
  check('builds the theme grid and options', out.themes >= 6 && out.options >= 1);
  check('mounts the top-bar tab, not a gear', doc.getElementById('oms-gear') && doc.getElementById('oms-gear').innerHTML.includes('oh-my-steam'));
  check('mounts the overlay panel', !!doc.getElementById('oms-panel'));
}

console.log(failures === 0 ? '\nALL PASS' : `\n${failures} FAILED`);
process.exit(failures === 0 ? 0 : 1);
