//! Detours `CreateProcessInternalW` so the top-level `steamwebhelper.exe` is started with a
//! private CDP pipe instead of the TCP debugging port.
//!
//! Only the browser process launch is rewritten (see [`webhelper_launch::is_browser_launch`]);
//! CEF's GPU and renderer relaunches pass through untouched. The parent ends of the pipe are
//! handed to [`relay`], which (from step 2 on) bridges them to the per-user agent over a named
//! pipe. Until then the relay only drains the pipe so Chromium never blocks.

use std::ffi::c_void;
use std::sync::atomic::{AtomicBool, AtomicUsize, Ordering};

use webhelper_launch::{ChildPipeHandles, is_browser_launch, with_debugging_pipe};
use windows_sys::Win32::Foundation::{
    CloseHandle, HANDLE, HANDLE_FLAG_INHERIT, INVALID_HANDLE_VALUE, SetHandleInformation,
};
use windows_sys::Win32::Security::SECURITY_ATTRIBUTES;
use windows_sys::Win32::System::LibraryLoader::{GetModuleHandleW, GetProcAddress};
use windows_sys::Win32::System::Pipes::CreatePipe;

use crate::log;

/// Signature of `kernelbase!CreateProcessInternalW`, which `CreateProcessW` forwards to.
type CreateProcessInternalW = unsafe extern "system" fn(
    user_token: HANDLE,
    application_name: *const u16,
    command_line: *mut u16,
    process_attributes: *const SECURITY_ATTRIBUTES,
    thread_attributes: *const SECURITY_ATTRIBUTES,
    inherit_handles: i32,
    creation_flags: u32,
    environment: *const c_void,
    current_directory: *const u16,
    startup_info: *mut c_void,
    process_information: *mut c_void,
    new_token: *mut HANDLE,
) -> i32;

static ORIGINAL: AtomicUsize = AtomicUsize::new(0);
static INSTALLED: AtomicBool = AtomicBool::new(false);

/// Installs the detour. Called once from a worker thread, off the loader lock.
pub fn install() {
    if INSTALLED.swap(true, Ordering::SeqCst) {
        return;
    }
    let Some(target) = resolve_target() else {
        log::line("CreateProcessInternalW not found in kernelbase.dll or kernel32.dll");
        return;
    };
    match install_hook(target) {
        Ok(()) => log::line("hook installed on CreateProcessInternalW"),
        Err(status) => log::line(&format!("hook install failed: MinHook status {status:?}")),
    }
}

fn resolve_target() -> Option<*mut c_void> {
    for module in [c"kernelbase.dll", c"kernel32.dll"] {
        let wide: Vec<u16> = module
            .to_bytes()
            .iter()
            .map(|&b| u16::from(b))
            .chain([0])
            .collect();
        // SAFETY: `wide` is a NUL-terminated UTF-16 string; the returned handle is borrowed.
        let handle = unsafe { GetModuleHandleW(wide.as_ptr()) };
        if handle.is_null() {
            continue;
        }
        // SAFETY: `handle` is a loaded module and the proc name is NUL-terminated.
        let proc =
            unsafe { GetProcAddress(handle, c"CreateProcessInternalW".as_ptr().cast::<u8>()) };
        if let Some(address) = proc {
            return Some(address as *mut c_void);
        }
    }
    None
}

fn install_hook(target: *mut c_void) -> Result<(), minhook::MH_STATUS> {
    // SAFETY: `target` is the real CreateProcessInternalW and `detour` matches its ABI. MinHook
    // writes the trampoline and returns the original entry point, stored for pass-through.
    let original = unsafe { minhook::MinHook::create_hook(target, detour as *mut c_void) }?;
    ORIGINAL.store(original as usize, Ordering::SeqCst);
    // SAFETY: the hook was just created; enabling it is the documented next step.
    unsafe { minhook::MinHook::enable_all_hooks() }
}

unsafe extern "system" fn detour(
    user_token: HANDLE,
    application_name: *const u16,
    command_line: *mut u16,
    process_attributes: *const SECURITY_ATTRIBUTES,
    thread_attributes: *const SECURITY_ATTRIBUTES,
    inherit_handles: i32,
    creation_flags: u32,
    environment: *const c_void,
    current_directory: *const u16,
    startup_info: *mut c_void,
    process_information: *mut c_void,
    new_token: *mut HANDLE,
) -> i32 {
    let original = original_fn();

    let pass_through = || {
        // SAFETY: forwards the caller's own arguments to the original function, unchanged.
        unsafe {
            original(
                user_token,
                application_name,
                command_line,
                process_attributes,
                thread_attributes,
                inherit_handles,
                creation_flags,
                environment,
                current_directory,
                startup_info,
                process_information,
                new_token,
            )
        }
    };

    if command_line.is_null() {
        return pass_through();
    }
    // SAFETY: Win32 passes a NUL-terminated command line; `read_wide` reads only up to the NUL.
    let command = unsafe { read_wide(command_line) };
    if !is_browser_launch(&command) {
        return pass_through();
    }

    let Some(pipe) = CdpPipe::create() else {
        log::line("failed to create CDP pipe; launching steamwebhelper unmodified");
        return pass_through();
    };

    let rewritten = with_debugging_pipe(&command, pipe.child_handles());
    log::line("rewriting steamwebhelper launch with a private CDP pipe");
    let mut wide: Vec<u16> = rewritten.encode_utf16().chain([0]).collect();
    // SAFETY: `wide` outlives the call; the original reads it and may edit it in place. Passing
    // bInheritHandles = TRUE lets the child inherit the pipe ends created above.
    let result = unsafe {
        original(
            user_token,
            application_name,
            wide.as_mut_ptr(),
            process_attributes,
            thread_attributes,
            1,
            creation_flags,
            environment,
            current_directory,
            startup_info,
            process_information,
            new_token,
        )
    };
    pipe.after_spawn(result != 0);
    result
}

fn original_fn() -> CreateProcessInternalW {
    let address = ORIGINAL.load(Ordering::SeqCst);
    // SAFETY: `address` is the trampoline MinHook returned for the real function.
    unsafe { std::mem::transmute::<usize, CreateProcessInternalW>(address) }
}

/// Reads a NUL-terminated UTF-16 string into a `String`.
///
/// # Safety
/// `ptr` must point to a NUL-terminated UTF-16 string valid for reads up to and including the NUL.
unsafe fn read_wide(ptr: *const u16) -> String {
    let mut len = 0usize;
    loop {
        // SAFETY: the caller guarantees a NUL terminator, so the index stays in bounds.
        let at = unsafe { ptr.add(len) };
        // SAFETY: `at` points inside the string by the invariant above.
        let code_unit = unsafe { *at };
        if code_unit == 0 {
            break;
        }
        len += 1;
    }
    // SAFETY: `ptr` is valid for `len` u16 reads by the loop above.
    let slice = unsafe { std::slice::from_raw_parts(ptr, len) };
    String::from_utf16_lossy(slice)
}

/// The two pipes between this loader (parent) and Chromium (child), one per direction.
struct CdpPipe {
    parent_read: HANDLE,
    parent_write: HANDLE,
    child_read: HANDLE,
    child_write: HANDLE,
}

impl CdpPipe {
    fn create() -> Option<Self> {
        let mut sa = SECURITY_ATTRIBUTES {
            nLength: u32::try_from(size_of::<SECURITY_ATTRIBUTES>()).unwrap_or(0),
            lpSecurityDescriptor: std::ptr::null_mut(),
            bInheritHandle: 1,
        };
        let mut child_read = INVALID_HANDLE_VALUE;
        let mut parent_write = INVALID_HANDLE_VALUE;
        let mut parent_read = INVALID_HANDLE_VALUE;
        let mut child_write = INVALID_HANDLE_VALUE;
        // SAFETY: the out-handles are valid to write and `sa` lives across the call.
        let first =
            unsafe { CreatePipe(&raw mut child_read, &raw mut parent_write, &raw mut sa, 0) };
        // SAFETY: as above, for the second direction.
        let second =
            unsafe { CreatePipe(&raw mut parent_read, &raw mut child_write, &raw mut sa, 0) };
        if first == 0 || second == 0 {
            return None;
        }
        // The parent ends must not leak into the child, or Chromium holds them open forever.
        // SAFETY: `parent_write` is a valid handle.
        unsafe { SetHandleInformation(parent_write, HANDLE_FLAG_INHERIT, 0) };
        // SAFETY: `parent_read` is a valid handle.
        unsafe { SetHandleInformation(parent_read, HANDLE_FLAG_INHERIT, 0) };
        Some(Self {
            parent_read,
            parent_write,
            child_read,
            child_write,
        })
    }

    fn child_handles(&self) -> ChildPipeHandles {
        ChildPipeHandles {
            read: self.child_read as usize,
            write: self.child_write as usize,
        }
    }

    /// Closes the child ends (now owned by the spawned process) and starts the in-process injector.
    fn after_spawn(self, spawned: bool) {
        // SAFETY: our copy of the child read end is unused after the spawn.
        unsafe { CloseHandle(self.child_read) };
        // SAFETY: our copy of the child write end is unused after the spawn.
        unsafe { CloseHandle(self.child_write) };
        if spawned {
            // Dev mode: relay CDP to a named pipe so a dev tool (cdpdev) can drive and inspect the
            // live Steam without restarts. Production injects in-process, with no pipe and no agent.
            if std::env::var_os("OMS_DEV").is_some() {
                relay::start(self.parent_read, self.parent_write);
            } else {
                crate::inject::start(self.parent_read, self.parent_write);
            }
        } else {
            // SAFETY: no child inherited them, so the parent ends are ours to close.
            unsafe { CloseHandle(self.parent_read) };
            // SAFETY: as above.
            unsafe { CloseHandle(self.parent_write) };
        }
    }
}

mod relay {
    use std::sync::atomic::{AtomicUsize, Ordering};

    use windows_sys::Win32::Foundation::{CloseHandle, HANDLE};
    use windows_sys::Win32::Storage::FileSystem::{ReadFile, WriteFile};
    use windows_sys::Win32::System::Pipes::DisconnectNamedPipe;

    use crate::log;
    use crate::pipe_server;

    /// Overlapped I/O on the named-pipe handle. The pipe is created with `FILE_FLAG_OVERLAPPED`, so a
    /// read on one thread and a write on another do not serialise on the handle.
    mod ov {
        use windows_sys::Win32::Foundation::{
            CloseHandle, ERROR_IO_PENDING, ERROR_PIPE_CONNECTED, GetLastError, HANDLE,
        };
        use windows_sys::Win32::Storage::FileSystem::{ReadFile, WriteFile};
        use windows_sys::Win32::System::IO::{GetOverlappedResult, OVERLAPPED};
        use windows_sys::Win32::System::Pipes::ConnectNamedPipe;
        use windows_sys::Win32::System::Threading::CreateEventW;

        struct Event(HANDLE);

        impl Event {
            fn new() -> Option<Event> {
                // SAFETY: an unnamed, manual-reset, initially-unsignalled event.
                let handle = unsafe { CreateEventW(std::ptr::null(), 1, 0, std::ptr::null()) };
                if handle.is_null() {
                    None
                } else {
                    Some(Event(handle))
                }
            }
        }

        impl Drop for Event {
            fn drop(&mut self) {
                // SAFETY: `self.0` is the event this type created.
                unsafe { CloseHandle(self.0) };
            }
        }

        fn overlapped(event: HANDLE) -> OVERLAPPED {
            // SAFETY: OVERLAPPED is plain-old-data; zeroing then setting hEvent is the documented init.
            let mut value: OVERLAPPED = unsafe { std::mem::zeroed() };
            value.hEvent = event;
            value
        }

        /// Waits for an overlapped op started by `started` to finish, returning the bytes moved.
        fn finish(handle: HANDLE, op: &mut OVERLAPPED, started: i32) -> Option<u32> {
            if started == 0 {
                // SAFETY: reads this thread's last error code.
                let error = unsafe { GetLastError() };
                if error != ERROR_IO_PENDING {
                    return None;
                }
            }

            let mut moved = 0u32;
            // SAFETY: `handle` and `op` are valid; the non-zero flag waits for completion.
            let ok = unsafe { GetOverlappedResult(handle, op, &raw mut moved, 1) };
            if ok == 0 { None } else { Some(moved) }
        }

        /// Waits for an agent to connect to the pipe.
        pub fn connect(handle: HANDLE) -> bool {
            let Some(event) = Event::new() else {
                return false;
            };
            let mut op = overlapped(event.0);
            // SAFETY: `handle` is a valid overlapped pipe; `op` lives across the wait in `finish`.
            let started = unsafe { ConnectNamedPipe(handle, &raw mut op) };
            if started == 0 {
                // SAFETY: reads this thread's last error code.
                let error = unsafe { GetLastError() };
                if error == ERROR_PIPE_CONNECTED {
                    return true; // a client connected between create and connect
                }
            }

            finish(handle, &mut op, started).is_some()
        }

        /// Reads up to `buffer.len()` bytes; returns the count, or None on error or end.
        pub fn read(handle: HANDLE, buffer: &mut [u8]) -> Option<usize> {
            let event = Event::new()?;
            let mut op = overlapped(event.0);
            let len = u32::try_from(buffer.len()).unwrap_or(u32::MAX);
            // SAFETY: `handle` is valid; `buffer`/`op` live across the wait in `finish`.
            let started = unsafe {
                ReadFile(
                    handle,
                    buffer.as_mut_ptr(),
                    len,
                    std::ptr::null_mut(),
                    &raw mut op,
                )
            };
            finish(handle, &mut op, started)
                .map(|moved| moved as usize)
                .filter(|&n| n > 0)
        }

        /// Writes the whole slice, returning false on error.
        pub fn write_all(handle: HANDLE, mut data: &[u8]) -> bool {
            while !data.is_empty() {
                let Some(event) = Event::new() else {
                    return false;
                };
                let mut op = overlapped(event.0);
                let len = u32::try_from(data.len()).unwrap_or(u32::MAX);
                // SAFETY: `handle` is valid; `data`/`op` live across the wait in `finish`.
                let started = unsafe {
                    WriteFile(
                        handle,
                        data.as_ptr(),
                        len,
                        std::ptr::null_mut(),
                        &raw mut op,
                    )
                };
                let Some(moved) = finish(handle, &mut op, started) else {
                    return false;
                };
                if moved == 0 {
                    return false;
                }

                data = &data[moved as usize..];
            }

            true
        }
    }

    const CHUNK: u32 = 4096;

    /// The connected agent's pipe handle (as usize), or 0 when no agent is connected. The CDP
    /// reader thread checks this each time Steam produces output.
    static CLIENT: AtomicUsize = AtomicUsize::new(0);

    /// Bridges Steam's CDP pipe to the per-user agent. Two permanent threads run for the life of
    /// Steam: one drains Steam's output (so CEF never blocks, even before an agent connects) and
    /// forwards it to the connected agent; the other accepts agents and forwards their commands.
    pub fn start(parent_read: HANDLE, parent_write: HANDLE) {
        let read = parent_read as usize;
        let write = parent_write as usize;
        std::thread::spawn(move || drain_steam(read as HANDLE));
        std::thread::spawn(move || accept_loop(write as HANDLE));
    }

    /// Reads Steam's CDP output forever, forwarding to the agent when one is connected and
    /// discarding it otherwise. Draining unconditionally is what stops CEF from blocking.
    fn drain_steam(cdp_read: HANDLE) {
        let mut buffer = [0u8; CHUNK as usize];
        let mut read_bytes = 0u32;
        loop {
            // SAFETY: `cdp_read` is valid; buffer and count are valid for the read.
            let ok = unsafe {
                ReadFile(
                    cdp_read,
                    buffer.as_mut_ptr(),
                    CHUNK,
                    &raw mut read_bytes,
                    std::ptr::null_mut(),
                )
            };
            if ok == 0 || read_bytes == 0 {
                break;
            }

            // Never log CDP payloads: they can carry the session's cookies and tokens.
            let client = CLIENT.load(Ordering::Acquire);
            if client != 0 {
                ov::write_all(client as HANDLE, &buffer[..read_bytes as usize]);
            }
        }
    }

    /// Accepts one agent at a time and forwards its commands to Steam, re-accepting on disconnect.
    fn accept_loop(cdp_write: HANDLE) {
        let Some(name) = pipe_server::pipe_name() else {
            log::line("could not resolve the user SID; CDP relay not started");
            return;
        };
        log::line(&format!("CDP relay accepting agents on {name}"));

        loop {
            let Some(server) = pipe_server::create(&name) else {
                log::line("failed to create the named pipe server");
                return;
            };

            ov::connect(server);
            CLIENT.store(server as usize, Ordering::Release);
            log::line("agent connected");

            forward_commands(server, cdp_write);

            CLIENT.store(0, Ordering::Release);
            // SAFETY: `server` is this loop's pipe; disconnect and close it before re-accepting.
            unsafe { DisconnectNamedPipe(server) };
            // SAFETY: as above.
            unsafe { CloseHandle(server) };
            log::line("agent disconnected");
        }
    }

    /// Reads one agent's commands and writes them to Steam, until the agent disconnects.
    fn forward_commands(client: HANDLE, cdp_write: HANDLE) {
        let mut buffer = [0u8; CHUNK as usize];
        while let Some(read_bytes) = ov::read(client, &mut buffer) {
            if !write_all(cdp_write, &buffer[..read_bytes]) {
                break;
            }
        }
    }

    /// Writes the whole slice to `dst`, looping over partial writes.
    fn write_all(dst: HANDLE, mut data: &[u8]) -> bool {
        while !data.is_empty() {
            let mut written = 0u32;
            let len = u32::try_from(data.len()).unwrap_or(u32::MAX);
            // SAFETY: `dst` is a valid handle; `data` is valid for `len` bytes.
            let ok = unsafe {
                WriteFile(
                    dst,
                    data.as_ptr(),
                    len,
                    &raw mut written,
                    std::ptr::null_mut(),
                )
            };
            if ok == 0 || written == 0 {
                return false;
            }

            data = &data[written as usize..];
        }

        true
    }
}
