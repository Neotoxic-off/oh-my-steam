//! `oh-my-steam` native loader, built as `version.dll` in the Steam directory.
//!
//! Steam imports `version.dll`, so dropping this beside `steam.exe` loads it into the Steam
//! process. [`proxy`] forwards the genuine version API; [`hook`] detours
//! `CreateProcessInternalW` so the top-level `steamwebhelper.exe` starts with a private CDP pipe
//! this loader owns, with no TCP port and no debug flag file.

mod cdp;
mod hook;
mod inject;
mod log;
mod pipe_server;
mod proxy;

use windows_sys::Win32::Foundation::{HMODULE, MAX_PATH};
use windows_sys::Win32::System::LibraryLoader::GetModuleFileNameW;
use windows_sys::Win32::System::SystemServices::DLL_PROCESS_ATTACH;

/// Entry point the loader calls for this DLL. Kept tiny: it must not block the loader lock, so
/// the hook is installed on a worker thread and real work happens there.
///
/// # Safety
/// Called by the Windows loader with the documented `DllMain` contract.
#[unsafe(no_mangle)]
pub extern "system" fn DllMain(
    _module: HMODULE,
    reason: u32,
    _reserved: *mut core::ffi::c_void,
) -> i32 {
    if reason == DLL_PROCESS_ATTACH {
        // Resolve the real version.dll exports before Steam can call our forwarders.
        proxy::init();
        if host_is_steam() {
            // Installing the detour touches page protections and loads nothing new, but keep it
            // off the loader lock to stay within the DllMain contract.
            std::thread::spawn(hook::install);
        }
    }
    1
}

/// True when the hosting process image is `steam.exe`, so we never hook unrelated processes that
/// happen to load a `version.dll` from the same directory.
fn host_is_steam() -> bool {
    let mut buffer = [0u16; MAX_PATH as usize];
    // SAFETY: passing a null module handle asks for this process's image path; MAX_PATH matches
    // the buffer length and the returned value is the count written.
    let len =
        unsafe { GetModuleFileNameW(std::ptr::null_mut(), buffer.as_mut_ptr(), MAX_PATH) } as usize;
    if len == 0 || len > buffer.len() {
        return false;
    }
    let path = String::from_utf16_lossy(&buffer[..len]).to_ascii_lowercase();
    path.ends_with("\\steam.exe")
}
