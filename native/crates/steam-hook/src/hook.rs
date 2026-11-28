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
    log::line(&format!("rewriting steamwebhelper launch: {rewritten}"));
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

    /// Closes the child ends (now owned by the spawned process) and starts the relay.
    fn after_spawn(self, spawned: bool) {
        // SAFETY: our copy of the child read end is unused after the spawn.
        unsafe { CloseHandle(self.child_read) };
        // SAFETY: our copy of the child write end is unused after the spawn.
        unsafe { CloseHandle(self.child_write) };
        if spawned {
            relay::start(self.parent_read, self.parent_write);
        } else {
            // SAFETY: no child inherited them, so the parent ends are ours to close.
            unsafe { CloseHandle(self.parent_read) };
            // SAFETY: as above.
            unsafe { CloseHandle(self.parent_write) };
        }
    }
}

mod relay {
    use windows_sys::Win32::Foundation::{CloseHandle, HANDLE};
    use windows_sys::Win32::Storage::FileSystem::ReadFile;

    use crate::log;

    const CHUNK: u32 = 4096;

    /// Bridges the CDP pipe to the per-user agent. Step 1 only drains the read side so Chromium's
    /// protocol writes never block; the named-pipe bridge to the agent lands in step 2.
    pub fn start(parent_read: HANDLE, parent_write: HANDLE) {
        let read = parent_read as usize;
        let write = parent_write as usize;
        std::thread::spawn(move || drain(read as HANDLE, write as HANDLE));
    }

    fn drain(read: HANDLE, write: HANDLE) {
        log::line("CDP pipe relay started (drain mode)");
        let mut buffer = [0u8; CHUNK as usize];
        let mut read_bytes = 0u32;
        loop {
            // SAFETY: `read` is the valid parent read end; buffer and count are valid for writes.
            let ok = unsafe {
                ReadFile(
                    read,
                    buffer.as_mut_ptr(),
                    CHUNK,
                    &raw mut read_bytes,
                    std::ptr::null_mut(),
                )
            };
            if ok == 0 || read_bytes == 0 {
                break;
            }
        }
        // SAFETY: both ends are owned by this thread once the loop ends.
        unsafe { CloseHandle(read) };
        // SAFETY: as above.
        unsafe { CloseHandle(write) };
        log::line("CDP pipe relay ended");
    }
}
