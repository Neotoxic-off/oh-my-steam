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
    this.tag = tag; this.tagName = (tag || '').toUpperCase(); this.id = ''; this._text = '';
    this.innerHTML = ''; this.title = ''; this.className = ''; this.dataset = {}; this.style = {};
    this.children = []; this.parentElement = null; this.ownerDoc = null;
    this.classList = new FakeClassList(); this.onclick = null; this.oninput = null;
  }
  appendChild(node) {
    node.parentElement = this;
    const adopt = (n) => { n.ownerDoc = this.ownerDoc; n.children.forEach(adopt); };
    adopt(node);
    this.children.push(node);
    return node;
  }
  get textContent() { return this.children.length ? this.children.map((c) => c.textContent).join('') : this._text; }
  set textContent(v) { this.children = []; this._text = v; }
  setAttribute(k, v) { this[k] = v; }
  removeAttribute(k) { delete this[k]; }
  addEventListener() {}
  contains(node) { for (let n = node; n; n = n.parentElement) if (n === this) return true; return false; }
  closest(sel) {
    const id = sel.startsWith('#') ? sel.slice(1) : null;
    for (let n = this; n; n = n.parentElement) if (id && n.id === id) return n;
    return null;
  }
  cloneNode() {
    const copy = new FakeElement(this.tag);
    copy._text = this._text; copy.className = this.className; copy.innerHTML = this.innerHTML;
    this.children.forEach((c) => copy.appendChild(c.cloneNode(true)));
    return copy;
  }
  querySelectorAll() { return []; }
}
class FakeDocument {
  constructor() {
    this.observers = [];
    this.documentElement = this._make('html');
    this.head = this._make('head');
    this.body = this._make('body');
    this.documentElement.appendChild(this.head);
    this.documentElement.appendChild(this.body);
  }
  _make(tag) { const e = new FakeElement(tag); e.ownerDoc = this; return e; }
  createElement(tag) { return this._make(tag); }
  _all() { const out = []; const walk = (n) => n.children.forEach((c) => { out.push(c); walk(c); }); walk(this.documentElement); return out; }
  getElementById(id) { return this._all().find((e) => e.id === id) || null; }
  querySelectorAll() { return this._all(); }
  addEventListener(type, fn) { (this.listeners ||= []).push({ type, fn }); }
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
const removeNode = (el) => { if (el && el.parentElement) el.parentElement.children = el.parentElement.children.filter((c) => c !== el); };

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
  check('reports how many popups it themed', out.applied === 3);

  // A window reloads its document: the load handler must re-apply.
  const main = popups[0];
  removeNode(styleOf(main));
  main._win.loadHandlers.forEach((fn) => fn());
  check('re-applies when the window reloads (load event)', !!styleOf(main));

  // Steam rebuilds the DOM and drops our <style>: the observer must put it back.
  removeNode(styleOf(main));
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
  check('falls back to a pill when no nav is present', out.trigger === 'pill');
  check('pill is labelled oh-my-steam', doc.getElementById('oms-gear') && doc.getElementById('oms-gear').innerHTML.includes('oh-my-steam'));
  check('mounts the overlay panel', !!doc.getElementById('oms-panel'));
}

// ---- panel.js: real tab cloned into the nav ---------------------------------
console.log('panel.js nav tab');
{
  const popups = [popup('SP Desktop_uid0')];
  installGlobals(popups);
  const doc = popups[0]._doc;
  const strip = doc.createElement('div'); strip.className = 'main_nav';
  for (const label of ['Store', 'Library', 'Community']) {
    const tab = doc.createElement('a'); tab.className = 'tab_link';
    const span = doc.createElement('span'); span.textContent = label;
    tab.appendChild(span); strip.appendChild(tab);
  }
  doc.body.appendChild(strip);

  const out = JSON.parse(loadScript('panel.js'));
  const mine = doc.getElementById('oms-gear');
  check('uses a real nav tab, not a pill', out.trigger === 'tab');
  check('inserts the tab into the nav strip', mine && mine.parentElement === strip && strip.children.length === 4);
  check('labels the cloned tab oh-my-steam', mine && mine.textContent === 'oh-my-steam');
  check('keeps the native tab class', mine && mine.className.includes('tab_link'));

  const click = (target) => doc.listeners.filter((l) => l.type === 'click')
    .forEach((l) => l.fn({ target, preventDefault() {}, stopPropagation() {} }));
  const label = [...mine.children][0] || mine; // click lands on a child, as in Steam
  click(label);
  check('clicking inside the tab opens the panel', doc.getElementById('oms-panel').classList.contains('open'));

  strip.children = strip.children.filter((c) => c !== mine);
  doc.observers.forEach((o) => o.cb());
  check('re-adds the tab when the nav rebuilds', !!doc.getElementById('oms-gear'));
}

// ---- DLL bootstrapper: same wrapper the injector builds and re-runs on refresh ----
console.log('loader_boot wrapper');
{
  // Mirror native loader_boot: wait for webpack + g_PopupManager, then load(css) and run panel().
  const css = 'body{background:red}';
  const loaderText = readFileSync(join(AGENT, 'loader.js'), 'utf8');
  const panelText = readFileSync(join(AGENT, 'panel.js'), 'utf8');
  const boot = `(()=>{const css=${JSON.stringify(css)};const load=${loaderText};const panel=()=>{${panelText}};`
    + `const ready=()=>Object.keys(window).some(k=>k.startsWith('webpackChunk'))&&window.g_PopupManager;`
    + `const run=()=>{try{if(!ready())return setTimeout(run,200);load(css);panel();}catch(e){setTimeout(run,300);}};run();})()`;

  const popups = [popup('SP Desktop_uid0')];
  installGlobals(popups);
  let valid = true;
  try { (0, eval)(boot); } catch (e) { valid = false; console.log('  boot threw: ' + e.message); }
  check('boot wrapper is valid JS and runs', valid);
  check('boot applies the theme once ready', !!styleOf(popups[0]));
  check('boot mounts the panel pill/tab once ready', !!popups[0]._doc.getElementById('oms-gear'));
}

console.log(failures === 0 ? '\nALL PASS' : `\n${failures} FAILED`);
process.exit(failures === 0 ? 0 : 1);
