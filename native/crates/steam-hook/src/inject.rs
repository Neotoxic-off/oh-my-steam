//! Drives the in-process CDP client: discovers Steam's targets and injects the active theme into
//! each — the client UI and its settings panel, the Store/Community web pages, and the login window.
//!
//! The active files are written by the `WinUI` app (already sanitized) under
//! `%LOCALAPPDATA%\oh-my-steam\active\`. The DLL only reads and injects them.

use std::collections::HashSet;
use std::path::PathBuf;
use std::sync::Arc;

use serde_json::{Value, json};
use windows_sys::Win32::Foundation::HANDLE;

use crate::cdp::CdpClient;
use crate::log;

#[derive(Clone, Copy, PartialEq, Eq, Debug)]
enum Role {
    Ignore,
    Shared,
    Web,
    Login,
}

struct Theme {
    loader: String,
    css: String,
    panel: Option<String>,
    web: String,
    root: String,
}

/// Starts the injector thread. Takes ownership of both CDP pipe ends.
pub fn start(parent_read: HANDLE, parent_write: HANDLE) {
    let read = parent_read as usize;
    let write = parent_write as usize;
    std::thread::spawn(move || run(read as HANDLE, write as HANDLE));
}

fn run(parent_read: HANDLE, parent_write: HANDLE) {
    let Some(theme) = load_theme() else {
        log::line("no active theme on disk; nothing to inject");
        // Still drain the pipe so CEF never blocks.
        let (_client, events) = CdpClient::start(parent_read, parent_write);
        drop(events);
        return;
    };

    let (client, events) = CdpClient::start(parent_read, parent_write);
    // Discover targets without auto-attaching: browser-level auto-attach pauses the render process
    // and stalls Steam's UI. We attach only the pages we theme, explicitly, once their URL is known.
    client.send("Target.setDiscoverTargets", json!({ "discover": true }), None);
    log::line("injector watching for Steam targets");

    // A target is announced with an empty url, then filled by `targetInfoChanged`; (re)classify on
    // both, and attach each themeable page once.
    let mut themed: HashSet<String> = HashSet::new();

    while let Ok(event) = events.recv() {
        let method = event.get("method").and_then(Value::as_str);
        if method != Some("Target.targetCreated") && method != Some("Target.targetInfoChanged") {
            continue;
        }
        try_theme(&client, &theme, &event["params"]["targetInfo"], &mut themed);
    }
}

fn try_theme(client: &Arc<CdpClient>, theme: &Theme, info: &Value, themed: &mut HashSet<String>) {
    let Some(target_id) = info.get("targetId").and_then(Value::as_str) else {
        return;
    };
    log::line(&format!(
        "target type={} title={} url={}",
        info.get("type").and_then(Value::as_str).unwrap_or(""),
        info.get("title").and_then(Value::as_str).unwrap_or(""),
        info.get("url").and_then(Value::as_str).unwrap_or(""),
    ));

    let role = classify(info);
    if matches!(role, Role::Ignore) || themed.contains(target_id) {
        return;
    }
    let Some(session) = attach(client, target_id) else {
        return;
    };
    themed.insert(target_id.to_owned());
    apply(client, theme, role, &session);
}

fn attach(client: &Arc<CdpClient>, target_id: &str) -> Option<String> {
    client
        .send(
            "Target.attachToTarget",
            json!({ "targetId": target_id, "flatten": true }),
            None,
        )?
        .get("result")?
        .get("sessionId")?
        .as_str()
        .map(ToOwned::to_owned)
}

fn apply(client: &Arc<CdpClient>, theme: &Theme, role: Role, session: &str) {
    if matches!(role, Role::Ignore) {
        return;
    }

    match role {
        Role::Shared => {
            let boot = loader_boot(theme);
            evaluate(client, &boot, session);
            // Re-run on every document load (navigation/refresh). The boot waits for Steam's
            // webpack and g_PopupManager before applying, so a mid-load document still gets themed.
            client.send(
                "Page.addScriptToEvaluateOnNewDocument",
                json!({ "source": boot }),
                Some(session),
            );
        }
        Role::Web => {
            let web_css = format!("{}\n{}", theme.root, theme.web);
            let style = web_style(&web_css);
            evaluate(client, &style, session);
            client.send(
                "Page.addScriptToEvaluateOnNewDocument",
                json!({ "source": style }),
                Some(session),
            );
        }
        Role::Login => {
            let login_css = format!("{} html,body{{background:var(--oms-bg) !important}}", theme.root);
            let style = web_style(&login_css);
            evaluate(client, &style, session);
            client.send(
                "Page.addScriptToEvaluateOnNewDocument",
                json!({ "source": style }),
                Some(session),
            );
        }
        Role::Ignore => {}
    }
}

/// Builds the client bootstrapper. Steam creates its webpack registry and `g_PopupManager` after
/// the page target appears, so running the loader too early throws. This waits until both exist,
/// then applies the theme (loader) and the settings panel, retrying on error. It is used for the
/// first injection and, via `addScriptToEvaluateOnNewDocument`, re-run on every document load, so a
/// page refresh re-themes instead of losing the theme.
fn loader_boot(theme: &Theme) -> String {
    let panel = theme.panel.as_deref().unwrap_or("");
    format!(
        "(()=>{{const css={css};const load={loader};const panel=()=>{{{panel}}};\
         const ready=()=>Object.keys(window).some(k=>k.startsWith('webpackChunk'))&&window.g_PopupManager;\
         const run=()=>{{try{{if(!ready())return setTimeout(run,200);load(css);panel();}}\
         catch(e){{setTimeout(run,300);}}}};run();}})()",
        css = json_string(&theme.css),
        loader = theme.loader,
        panel = panel,
    )
}

/// window so a failure (no theme, no tab, dead click) can be diagnosed without guessing.
/// the trigger, so a production failure (no tab, dead click, lost theme) is visible in the log.
fn evaluate(client: &Arc<CdpClient>, expression: &str, session: &str) -> Option<Value> {
    client.send(
        "Runtime.evaluate",
        json!({ "expression": expression, "returnByValue": true, "awaitPromise": true }),
        Some(session),
    )
}

/// Builds an expression that upserts one `<style id="oms-web">` holding `css`.
fn web_style(css: &str) -> String {
    format!(
        "(()=>{{let s=document.getElementById('oms-web');if(!s){{s=document.createElement('style');\
         s.id='oms-web';(document.head||document.documentElement).appendChild(s);}}s.textContent={};\
         return JSON.stringify({{href:location.href,bodyClass:(document.body&&document.body.className)||'',\
         bg:document.body&&getComputedStyle(document.body).backgroundColor}});}})()",
        json_string(css)
    )
}

fn classify(info: &Value) -> Role {
    if info.get("type").and_then(Value::as_str) != Some("page") {
        return Role::Ignore;
    }

    let title = info.get("title").and_then(Value::as_str).unwrap_or("");
    let url = info.get("url").and_then(Value::as_str).unwrap_or("");
    let host = host_of(url);

    if title == "SharedJSContext" && host.as_deref() == Some("steamloopback.host") {
        Role::Shared
    } else if matches!(host.as_deref(), Some("store.steampowered.com" | "steamcommunity.com")) {
        Role::Web
    } else if title.starts_with("Sign in to Steam") {
        Role::Login
    } else {
        Role::Ignore
    }
}

fn host_of(url: &str) -> Option<String> {
    let rest = url.split_once("://")?.1;
    let host = rest.split(['/', '?', '#']).next()?;
    if host.is_empty() { None } else { Some(host.to_ascii_lowercase()) }
}

fn json_string(text: &str) -> String {
    serde_json::to_string(text).unwrap_or_else(|_| "\"\"".to_owned())
}

fn load_theme() -> Option<Theme> {
    let base = active_dir()?;
    let loader = std::fs::read_to_string(base.join("loader.js")).ok()?;
    let css = std::fs::read_to_string(base.join("theme.css")).ok()?;
    let panel = std::fs::read_to_string(base.join("panel.js")).ok();
    let web = std::fs::read_to_string(base.join("web.css")).unwrap_or_default();
    let root = extract_root(&css).unwrap_or_default();
    Some(Theme { loader, css, panel, web, root })
}

fn active_dir() -> Option<PathBuf> {
    let local = std::env::var_os("LOCALAPPDATA")?;
    Some(PathBuf::from(local).join("oh-my-steam").join("active"))
}

/// Returns the first top-level `:root { ... }` block of `css`, braces included.
fn extract_root(css: &str) -> Option<String> {
    let mut search = 0;
    while let Some(found) = css[search..].find(":root") {
        let marker = search + found;
        let open = css[marker..].find('{')? + marker;
        if css[marker..open].trim() == ":root" {
            let mut depth = 0;
            for (offset, ch) in css[open..].char_indices() {
                if ch == '{' {
                    depth += 1;
                } else if ch == '}' {
                    depth -= 1;
                    if depth == 0 {
                        return Some(css[marker..=open + offset].to_owned());
                    }
                }
            }
            return None;
        }
        search = open;
    }
    None
}

#[cfg(test)]
mod tests {
    use super::{Role, classify, extract_root, host_of};
    use serde_json::json;

    fn info(target_type: &str, title: &str, url: &str) -> serde_json::Value {
        json!({ "type": target_type, "title": title, "url": url, "targetId": "t1" })
    }

    #[test]
    fn classifies_targets_by_type_and_url() {
        assert_eq!(
            classify(&info("page", "SharedJSContext", "https://steamloopback.host/index.html?x=1")),
            Role::Shared
        );
        assert_eq!(classify(&info("page", "Welcome", "https://store.steampowered.com/")), Role::Web);
        assert_eq!(classify(&info("page", "Community", "https://steamcommunity.com/app/1")), Role::Web);
        assert_eq!(classify(&info("page", "Sign in to Steam", "about:blank?createflags=4098")), Role::Login);
        assert_eq!(classify(&info("page", "", "about:blank?createflags=274")), Role::Ignore);
        assert_eq!(classify(&info("other", "SharedJSContext", "https://steamloopback.host/x")), Role::Ignore);
    }

    #[test]
    fn shared_requires_the_loopback_host_not_just_the_title() {
        assert_ne!(
            classify(&info("page", "SharedJSContext", "https://store.steampowered.com/")),
            Role::Shared
        );
    }

    #[test]
    fn host_of_parses_absolute_urls_only() {
        assert_eq!(host_of("https://store.steampowered.com/app").as_deref(), Some("store.steampowered.com"));
        assert_eq!(host_of("https://steamloopback.host/index.html?a=b").as_deref(), Some("steamloopback.host"));
        assert_eq!(host_of("about:blank?createflags=274"), None);
    }

    #[test]
    fn extract_root_returns_the_first_top_level_root_block() {
        assert_eq!(extract_root(":root{--oms-bg:#000}").as_deref(), Some(":root{--oms-bg:#000}"));
        // A `:root[...]` qualified rule is skipped in favour of the bare `:root` block.
        assert_eq!(
            extract_root(":root[data-x]{a:1} :root{--oms-bg:#111}").as_deref(),
            Some(":root{--oms-bg:#111}")
        );
        assert_eq!(extract_root("body{color:red}"), None);
    }
}
