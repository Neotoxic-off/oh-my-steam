//! A minimal Chrome `DevTools` Protocol client that runs in-process, on the pipe the hook created.
//!
//! CDP messages are NUL-terminated JSON. One reader thread drains Steam's output (so CEF never
//! blocks) and routes it: a message with an `id` resolves the matching `send`; a message with a
//! `method` is a protocol event, forwarded to the injector.

use std::collections::HashMap;
use std::sync::Mutex;
use std::sync::atomic::{AtomicU64, Ordering};
use std::sync::mpsc::{Receiver, Sender, channel};
use std::time::Duration;

use serde_json::Value;
use windows_sys::Win32::Foundation::HANDLE;
use windows_sys::Win32::Storage::FileSystem::{ReadFile, WriteFile};

const CHUNK: u32 = 8192;

/// Sends CDP commands and correlates responses by id. Cheap to clone the handle around as usize.
pub struct CdpClient {
    write: usize,
    next_id: AtomicU64,
    pending: Mutex<HashMap<u64, Sender<Value>>>,
    write_lock: Mutex<()>,
}

impl CdpClient {
    /// Starts the reader thread and returns the client plus the stream of protocol events.
    pub fn start(read: HANDLE, write: HANDLE) -> (std::sync::Arc<CdpClient>, Receiver<Value>) {
        let client = std::sync::Arc::new(CdpClient {
            write: write as usize,
            next_id: AtomicU64::new(1),
            pending: Mutex::new(HashMap::new()),
            write_lock: Mutex::new(()),
        });
        let (event_tx, event_rx) = channel();
        let reader = std::sync::Arc::clone(&client);
        let read_handle = read as usize;
        std::thread::spawn(move || reader.read_loop(read_handle as HANDLE, &event_tx));
        (client, event_rx)
    }

    /// Sends a command and waits up to 30s for its response (the full message), or None on failure.
    pub fn send(&self, method: &str, params: Value, session: Option<&str>) -> Option<Value> {
        let id = self.next_id.fetch_add(1, Ordering::SeqCst);
        let mut object = serde_json::Map::new();
        object.insert("id".to_owned(), Value::from(id));
        object.insert("method".to_owned(), Value::from(method));
        object.insert("params".to_owned(), params);
        if let Some(session_id) = session {
            object.insert("sessionId".to_owned(), Value::from(session_id));
        }
        let message = Value::Object(object);

        let (tx, rx) = channel();
        match self.pending.lock() {
            Ok(mut pending) => {
                pending.insert(id, tx);
            }
            Err(_) => return None,
        }

        let bytes = serde_json::to_vec(&message).ok()?;
        if !self.write_framed(&bytes) {
            return None;
        }

        rx.recv_timeout(Duration::from_secs(30)).ok()
    }

    fn write_framed(&self, json_bytes: &[u8]) -> bool {
        let Ok(_guard) = self.write_lock.lock() else {
            return false;
        };
        let handle = self.write as HANDLE;
        write_all(handle, json_bytes) && write_all(handle, &[0u8])
    }

    fn read_loop(&self, read: HANDLE, events: &Sender<Value>) {
        let mut buffer = [0u8; CHUNK as usize];
        let mut pending_bytes: Vec<u8> = Vec::new();
        let mut read_bytes = 0u32;
        loop {
            // SAFETY: `read` is a valid handle; the buffer and count are valid for the read.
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

            for &byte in &buffer[..read_bytes as usize] {
                if byte == 0 {
                    self.dispatch(&pending_bytes, events);
                    pending_bytes.clear();
                } else {
                    pending_bytes.push(byte);
                }
            }
        }
    }

    fn dispatch(&self, message_bytes: &[u8], events: &Sender<Value>) {
        let Ok(message) = serde_json::from_slice::<Value>(message_bytes) else {
            return;
        };

        if let Some(id) = message.get("id").and_then(Value::as_u64) {
            let sender = match self.pending.lock() {
                Ok(mut pending) => pending.remove(&id),
                Err(_) => None,
            };
            if let Some(sender) = sender {
                let _ = sender.send(message);
            }
        } else if message.get("method").is_some() {
            let _ = events.send(message);
        }
    }
}

/// Writes the whole slice to a synchronous handle.
fn write_all(handle: HANDLE, mut data: &[u8]) -> bool {
    while !data.is_empty() {
        let mut written = 0u32;
        let len = u32::try_from(data.len()).unwrap_or(u32::MAX);
        // SAFETY: `handle` is valid; `data` is valid for `len` bytes.
        let ok = unsafe {
            WriteFile(
                handle,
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
