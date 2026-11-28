//! Minimal append-only log to `%LOCALAPPDATA%\oh-my-steam\native.log`.
//!
//! The loader runs inside `steam.exe` with no console, so a file is the only way to see what the
//! detour did. Failures here are swallowed: logging must never take Steam down.

use std::fs::OpenOptions;
use std::io::Write as _;
use std::path::PathBuf;
use std::time::{SystemTime, UNIX_EPOCH};

/// Appends one timestamped line. Never panics and never propagates an error.
pub fn line(message: &str) {
    let Some(path) = log_path() else { return };
    if let Some(parent) = path.parent() {
        let _ = std::fs::create_dir_all(parent);
    }
    let Ok(mut file) = OpenOptions::new().create(true).append(true).open(&path) else {
        return;
    };
    let _ = writeln!(file, "{} {message}", unix_millis());
}

fn log_path() -> Option<PathBuf> {
    let base = std::env::var_os("LOCALAPPDATA")?;
    Some(PathBuf::from(base).join("oh-my-steam").join("native.log"))
}

fn unix_millis() -> u128 {
    SystemTime::now()
        .duration_since(UNIX_EPOCH)
        .map_or(0, |d| d.as_millis())
}
