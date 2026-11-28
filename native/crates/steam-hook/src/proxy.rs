//! Export forwarders for the real `version.dll`.
//!
//! Steam loads this crate as `VERSION.dll` from its own directory, which shadows the system one.
//! `steam.exe` and its modules still expect the genuine version API, so every export here is a
//! naked trampoline that jumps straight to `C:\Windows\System32\version.dll`. The real addresses
//! are resolved once by [`init`], called from `DllMain` before Steam's entry point runs.

use std::sync::atomic::{AtomicUsize, Ordering};

use windows_sys::Win32::Foundation::HMODULE;
use windows_sys::Win32::System::LibraryLoader::{GetProcAddress, LoadLibraryW};
use windows_sys::Win32::System::SystemInformation::GetSystemDirectoryW;

const SYSTEM_DIR_CAPACITY: u32 = 260;

/// One resolved real-export address per forwarder. A null slot means "not resolved"; the
/// trampoline jumps there and would fault, so [`init`] must succeed before Steam calls in.
macro_rules! forwarders {
    ($($slot:ident => $export:ident = $symbol:literal),+ $(,)?) => {
        $(
            static $slot: AtomicUsize = AtomicUsize::new(0);

            /// Naked trampoline: load the resolved real address and jump, leaving every argument
            /// register and the stack untouched so the call is transparent to Steam. The symbol
            /// keeps its exact Win32 name through `#[no_mangle]` so Steam's import binds to it.
            #[unsafe(no_mangle)]
            #[unsafe(naked)]
            pub extern "system" fn $export() {
                core::arch::naked_asm!(
                    "mov rax, qword ptr [rip + {slot}]",
                    "jmp rax",
                    slot = sym $slot,
                );
            }
        )+

        /// Resolves every forwarded export from the genuine system `version.dll`.
        ///
        /// Returns `false` if the real library or any expected export is missing, in which case
        /// the caller must leave Steam's own `version.dll` resolution alone (fail soft).
        pub fn init() -> bool {
            let module = load_real_version();
            if module.is_null() {
                return false;
            }
            $(
                let Some(address) = resolve(module, $symbol) else { return false; };
                $slot.store(address, Ordering::Release);
            )+
            true
        }
    };
}

forwarders! {
    GET_FILE_VERSION_INFO_SIZE_W => GetFileVersionInfoSizeW = c"GetFileVersionInfoSizeW",
    GET_FILE_VERSION_INFO_W => GetFileVersionInfoW = c"GetFileVersionInfoW",
    VER_QUERY_VALUE_W => VerQueryValueW = c"VerQueryValueW",
    VER_QUERY_VALUE_A => VerQueryValueA = c"VerQueryValueA",
    GET_FILE_VERSION_INFO_SIZE_A => GetFileVersionInfoSizeA = c"GetFileVersionInfoSizeA",
    GET_FILE_VERSION_INFO_A => GetFileVersionInfoA = c"GetFileVersionInfoA",
}

fn load_real_version() -> HMODULE {
    let mut path = vec![0u16; SYSTEM_DIR_CAPACITY as usize];
    // SAFETY: `path` has `SYSTEM_DIR_CAPACITY` slots; GetSystemDirectoryW writes at most that many
    // code units and returns the count written.
    let len = unsafe { GetSystemDirectoryW(path.as_mut_ptr(), SYSTEM_DIR_CAPACITY) } as usize;
    if len == 0 || len >= path.len() {
        return std::ptr::null_mut();
    }
    path.truncate(len);
    path.extend("\\version.dll\0".encode_utf16());
    // SAFETY: `path` is a valid NUL-terminated UTF-16 string, read only for the call's duration.
    unsafe { LoadLibraryW(path.as_ptr()) }
}

fn resolve(module: HMODULE, symbol: &core::ffi::CStr) -> Option<usize> {
    // SAFETY: `module` is a live library handle and `symbol` is NUL-terminated by construction.
    let proc = unsafe { GetProcAddress(module, symbol.as_ptr().cast::<u8>()) };
    proc.map(|address| address as usize)
}
