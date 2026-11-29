# oh-my-steam

Theme the Steam desktop client on Windows, with a focus on being light, safe and simple to use.

Steam's modern UI is a CEF/React app, so themes are CSS. A native loader (`version.dll`) in the Steam directory starts the top-level `steamwebhelper` with a **private CDP pipe** — no TCP debug port, no `.cef-enable-remote-debugging` file — and injects the selected theme into every Steam window.

## Status

Early work in progress. Windows only.

- [x] CSS theme format with class tokens (`{{Name}}`, `{{Anchor/Name}}`) resolved at runtime from Steam's webpack modules, so themes survive Steam's hashed class-name churn.
- [x] Starter theme: **Onyx** (flat dark, Epic-launcher-like).
- [x] Native loader: `CreateProcessInternalW` hook, private CDP pipe (no open port), version.dll export forwarding.
- [ ] Theme picking in the WinUI app: it fetches the signed catalogue, previews a theme, sanitizes it and applies it at the next Steam launch (restart Steam to see it). There is no theme tab inside Steam.
- [ ] Theme store (static, signed GitHub index).
- [ ] WinUI 3 installer / manager.

## Security

While the loader is active, the Steam client exposes a Chrome DevTools pipe owned by this process.
Themes are **CSS only** — no JS plugins. The loader never injects into login, Steam Guard or
purchase windows, and blocks remote URLs in theme CSS. See the design notes in `.chef.md`.

## Layout

- `native/` — Rust workspace: `steam-hook` (the `version.dll` loader) and `webhelper-launch` (pure, tested launch-rewrite logic).
- `themes/` — CSS themes, one folder per theme (`theme.json` + `theme.css`).

## License

MIT. See [LICENSE](LICENSE).
