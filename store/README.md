# oh-my-steam theme store

A static, signed catalogue of themes. No server.

- `index.json` — the catalogue. Each entry pins a theme to an exact `commit` and the `sha256`
  of its `theme.css`, so an installed theme can never silently change.
- `index.json.sig` — a detached ECDSA P-256 / SHA-256 signature of `index.json`, in base64.
- `signing-key.pub` — the public key (base64 SubjectPublicKeyInfo), pinned in the app. The app
  refuses any index whose signature does not verify under this key.

## Submitting a theme

1. Open a pull request that adds your theme under `themes/<id>/` (a `theme.json` and `theme.css`).
2. CI runs the CSS filter (`OhMySteam.Core`'s sanitizer): remote `url()`/`@import`, `[value`
   attribute selectors, `expression()`/`behavior`/`binding` and over-size CSS are rejected.
3. A maintainer reviews the theme and, on merge, regenerates and re-signs `index.json`:

   ```
   dotnet run --project app/tools/OhMySteam.StoreSign -- \
     sign store/index.json <private-key.pem> store/index.json.sig
   ```

The private key is never committed; it is a CI/maintainer secret.
