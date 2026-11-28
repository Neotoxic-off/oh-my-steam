//! Decides which Steam process launches get a private CDP pipe, and rewrites their command line.
//!
//! This crate is pure logic with no Win32 calls, so it keeps `unsafe_code = "forbid"` and is
//! fully unit-tested. The `steam-hook` crate calls it from inside its `CreateProcessInternalW`
//! detour.

const WEBHELPER_EXECUTABLE: &str = "steamwebhelper.exe";
const SUBPROCESS_SWITCH: &str = "--type=";

/// Inheritable pipe handles, as the numbers Chromium reads from `--remote-debugging-io-pipes`.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct ChildPipeHandles {
    pub read: usize,
    pub write: usize,
}

/// True when `command_line` starts the top-level `steamwebhelper.exe` browser process.
///
/// CEF relaunches the same executable for GPU, renderer and utility processes; those always
/// carry `--type=` and must stay untouched, or their debugging pipe would clash with the
/// browser's.
#[must_use]
pub fn is_browser_launch(command_line: &str) -> bool {
    let lowered = command_line.to_ascii_lowercase();
    lowered.contains(WEBHELPER_EXECUTABLE) && !lowered.contains(SUBPROCESS_SWITCH)
}

/// Returns `command_line` with Chromium's remote debugging switched to the given pipe handles.
#[must_use]
pub fn with_debugging_pipe(command_line: &str, handles: ChildPipeHandles) -> String {
    format!(
        "{} --remote-debugging-pipe --remote-debugging-io-pipes={},{}",
        command_line.trim_end(),
        handles.read,
        handles.write
    )
}

#[cfg(test)]
mod tests {
    use super::{ChildPipeHandles, is_browser_launch, with_debugging_pipe};

    #[test]
    fn is_browser_launch_matches_only_the_top_level_webhelper() {
        let cases = [
            (
                r#""C:\Program Files (x86)\Steam\bin\cef\cef.win64\steamwebhelper.exe" -nocrashdialog "-lang=en_US""#,
                true,
            ),
            (
                r#""C:\STEAM\BIN\CEF\CEF.WIN64\STEAMWEBHELPER.EXE" -lang=fr"#,
                true,
            ),
            (
                r#""C:\Steam\bin\cef\cef.win64\steamwebhelper.exe" --type=gpu-process --field-trial-handle=1"#,
                false,
            ),
            (
                r#""C:\Steam\bin\cef\cef.win64\steamwebhelper.exe" "--type=renderer""#,
                false,
            ),
            (r#""C:\Steam\steamerrorreporter.exe" -pid 42"#, false),
            ("", false),
        ];
        for (command_line, expected) in cases {
            assert_eq!(is_browser_launch(command_line), expected, "{command_line}");
        }
    }

    #[test]
    fn with_debugging_pipe_appends_switches_in_read_then_write_order() {
        let handles = ChildPipeHandles {
            read: 1940,
            write: 1944,
        };
        let rewritten = with_debugging_pipe(r#""steamwebhelper.exe" -lang=en "#, handles);
        assert_eq!(
            rewritten,
            r#""steamwebhelper.exe" -lang=en --remote-debugging-pipe --remote-debugging-io-pipes=1940,1944"#
        );
    }
}
