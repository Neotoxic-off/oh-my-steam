//! Creates the per-user named pipe that bridges Steam's CDP pipe to the agent.
//!
//! The pipe name carries the user's SID, so each logged-in user gets a distinct pipe. The pipe is
//! created with the token's default DACL, which grants access to this user and SYSTEM only.

use windows_sys::Win32::Foundation::{CloseHandle, HANDLE, INVALID_HANDLE_VALUE, LocalFree};
use windows_sys::Win32::Security::Authorization::ConvertSidToStringSidW;
use windows_sys::Win32::Security::{GetTokenInformation, TOKEN_QUERY, TokenUser};
use windows_sys::Win32::Storage::FileSystem::{FILE_FLAG_OVERLAPPED, PIPE_ACCESS_DUPLEX};
use windows_sys::Win32::System::Pipes::{
    CreateNamedPipeW, PIPE_READMODE_BYTE, PIPE_TYPE_BYTE, PIPE_WAIT,
};
use windows_sys::Win32::System::Threading::{GetCurrentProcess, OpenProcessToken};

const BUFFER_SIZE: u32 = 4096;

/// The pipe path for the current user, e.g. `\\.\pipe\oh-my-steam.S-1-5-21-...`.
pub fn pipe_name() -> Option<String> {
    current_user_sid().map(|sid| format!(r"\\.\pipe\oh-my-steam.{sid}"))
}

/// Creates a single-instance, byte-mode, duplex named pipe server.
pub fn create(name: &str) -> Option<HANDLE> {
    let wide: Vec<u16> = name.encode_utf16().chain([0]).collect();
    // shortcut: the pipe uses the token's default DACL (this user + SYSTEM), which keeps other
    // standard users out; a future version may pass an explicit user-only DACL for defence in
    // depth. Upgrade when hardening multi-user machines.
    // SAFETY: `wide` is a NUL-terminated name; a null security descriptor selects the default DACL.
    let handle = unsafe {
        CreateNamedPipeW(
            wide.as_ptr(),
            // Overlapped so the relay can read commands and write responses on the same handle from
            // two threads without the synchronous I/O manager serialising (and deadlocking) them.
            PIPE_ACCESS_DUPLEX | FILE_FLAG_OVERLAPPED,
            PIPE_TYPE_BYTE | PIPE_READMODE_BYTE | PIPE_WAIT,
            1,
            BUFFER_SIZE,
            BUFFER_SIZE,
            0,
            std::ptr::null(),
        )
    };
    if handle == INVALID_HANDLE_VALUE {
        None
    } else {
        Some(handle)
    }
}

fn current_user_sid() -> Option<String> {
    // SAFETY: returns a pseudo-handle to the current process; no cleanup needed.
    let process = unsafe { GetCurrentProcess() };
    let mut token: HANDLE = std::ptr::null_mut();
    // SAFETY: `process` is valid and `token` receives the opened token handle.
    let opened = unsafe { OpenProcessToken(process, TOKEN_QUERY, &raw mut token) };
    if opened == 0 {
        return None;
    }

    let sid = query_token_user(token);
    // SAFETY: `token` is the handle opened above and is no longer used.
    unsafe { CloseHandle(token) };
    sid
}

fn query_token_user(token: HANDLE) -> Option<String> {
    let mut needed = 0u32;
    // First call fails and reports the required buffer size.
    // SAFETY: a null buffer with zero length is the documented way to size the result.
    unsafe { GetTokenInformation(token, TokenUser, std::ptr::null_mut(), 0, &raw mut needed) };
    if needed == 0 {
        return None;
    }

    let mut buffer = vec![0u8; needed as usize];
    // SAFETY: `buffer` holds `needed` bytes, matching the length passed.
    let got = unsafe {
        GetTokenInformation(
            token,
            TokenUser,
            buffer.as_mut_ptr().cast(),
            needed,
            &raw mut needed,
        )
    };
    if got == 0 {
        return None;
    }

    // TOKEN_USER begins with SID_AND_ATTRIBUTES, whose first field is the Sid pointer. The Vec is
    // not 8-aligned, so read that pointer unaligned rather than form a TOKEN_USER reference.
    // SAFETY: GetTokenInformation filled `buffer` with a TOKEN_USER; its first bytes are the Sid.
    let sid = unsafe { std::ptr::read_unaligned(buffer.as_ptr().cast::<*mut core::ffi::c_void>()) };
    sid_to_string(sid)
}

fn sid_to_string(sid: *mut core::ffi::c_void) -> Option<String> {
    let mut wide: *mut u16 = std::ptr::null_mut();
    // SAFETY: `sid` is a valid SID; `wide` receives a LocalAlloc'd string we free below.
    let converted = unsafe { ConvertSidToStringSidW(sid, &raw mut wide) };
    if converted == 0 || wide.is_null() {
        return None;
    }

    // SAFETY: `wide` is a NUL-terminated string from the call above.
    let text = unsafe { read_wide(wide) };
    // SAFETY: `wide` was allocated by ConvertSidToStringSidW and is freed exactly once.
    unsafe { LocalFree(wide.cast()) };
    Some(text)
}

/// Reads a NUL-terminated UTF-16 string.
///
/// # Safety
/// `ptr` must point to a NUL-terminated UTF-16 string valid for reads up to the terminator.
unsafe fn read_wide(ptr: *const u16) -> String {
    let mut len = 0usize;
    loop {
        // SAFETY: the caller guarantees a terminator, so the index stays in bounds.
        let at = unsafe { ptr.add(len) };
        // SAFETY: `at` points inside the string by the invariant above.
        if unsafe { *at } == 0 {
            break;
        }
        len += 1;
    }
    // SAFETY: `ptr` is valid for `len` u16 reads by the loop above.
    let slice = unsafe { std::slice::from_raw_parts(ptr, len) };
    String::from_utf16_lossy(slice)
}
