use super::pipe::NamedPipeTransport;
use std::collections::VecDeque;
use std::sync::{Arc, Condvar, Mutex};
use std::thread;
use std::time::{Duration, Instant};
use tracing::{debug, warn};

const MAX_QUEUED: usize = 2048;
const MAX_SEND_ATTEMPTS: u32 = 10;
const PENDING_TTL: Duration = Duration::from_secs(300);

struct TimedMessage {
    data: Vec<u8>,
    enqueued_at: Instant,
}

pub struct MessageQueue {
    inner: Arc<Inner>,
}

#[derive(Default)]
struct Inner {
    state: Mutex<QueueState>,
    ready: Condvar,
}

#[derive(Default)]
struct QueueState {
    buf: VecDeque<TimedMessage>,
    closed: bool,
}

impl Inner {
    fn receive(&self, pending: &mut VecDeque<TimedMessage>) -> bool {
        let state = self.state.lock().unwrap_or_else(|e| e.into_inner());
        let mut state = self
            .ready
            .wait_while(state, |s| {
                !s.closed && s.buf.is_empty() && pending.is_empty()
            })
            .unwrap_or_else(|e| e.into_inner());
        pending.append(&mut state.buf);
        !state.closed
    }
}

impl MessageQueue {
    pub fn new(pipe_name: &str) -> Self {
        let inner = Arc::new(Inner::default());
        let consumer = Arc::clone(&inner);
        let pipe_name = pipe_name.to_owned();
        thread::spawn(move || {
            let mut transport = NamedPipeTransport::new(&pipe_name);
            let mut pending = VecDeque::new();
            while consumer.receive(&mut pending) {
                send_batch(&mut transport, &mut pending);
                if !pending.is_empty() {
                    thread::sleep(Duration::from_millis(500));
                    trim_pending(&mut pending);
                }
            }
            send_batch(&mut transport, &mut pending);
        });
        Self { inner }
    }

    pub fn enqueue(&self, data: Vec<u8>) {
        let mut state = self.inner.state.lock().unwrap_or_else(|e| e.into_inner());
        let buf = &mut state.buf;
        if buf.len() >= MAX_QUEUED {
            if let Some(pos) = buf.iter().position(|m| is_current_message(&m.data)) {
                buf.remove(pos);
                warn!(target: "message_queue", "Queue full, dropped one current message");
            } else {
                buf.pop_front();
                warn!(target: "message_queue", "Queue full, dropped oldest message");
            }
        }
        buf.push_back(TimedMessage {
            data,
            enqueued_at: Instant::now(),
        });
        drop(state);
        self.inner.ready.notify_one();
    }
}

impl Drop for MessageQueue {
    fn drop(&mut self) {
        self.inner
            .state
            .lock()
            .unwrap_or_else(|e| e.into_inner())
            .closed = true;
        self.inner.ready.notify_one();
    }
}

fn trim_pending(pending: &mut VecDeque<TimedMessage>) {
    let now = Instant::now();
    pending.retain(|m| {
        !is_current_message(&m.data) || now.duration_since(m.enqueued_at) < PENDING_TTL
    });
    if pending.len() > MAX_QUEUED {
        let overflow = pending.len() - MAX_QUEUED;
        pending.drain(..overflow);
        warn!(target: "message_queue", "Pending messages overflow, dropped {} oldest", overflow);
    }
}

fn is_current_message(data: &[u8]) -> bool {
    data.starts_with(br#"{"t":"current""#)
}

fn send_batch(transport: &mut NamedPipeTransport, pending: &mut VecDeque<TimedMessage>) {
    if pending.is_empty() {
        return;
    }
    if !transport.is_connected() {
        if let Err(e) = transport.connect() {
            debug!(target: "message_queue", "Pipe connect failed: {}", e);
            return;
        }
        debug!(target: "message_queue", "Pipe connected");
    }

    // 只在成功后出队，失败时保留原始缓冲及后续消息的顺序。
    while let Some(msg) = pending.front() {
        for attempt in 1..=MAX_SEND_ATTEMPTS {
            match transport.send(&msg.data) {
                Ok(()) => break,
                Err(e) => {
                    warn!(target: "message_queue", "Pipe send failed (attempt {}): {}", attempt, e);
                    transport.disconnect();
                    if attempt == MAX_SEND_ATTEMPTS {
                        return;
                    }
                    thread::sleep(Duration::from_millis(500 * attempt as u64));
                    if let Err(e) = transport.connect() {
                        warn!(target: "message_queue", "Reconnect failed: {}", e);
                    }
                }
            }
        }
        pending.pop_front();
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn distinguishes_current_from_state_changes() {
        assert!(is_current_message(br#"{"t":"current","p":"chrome.exe"}"#));
        assert!(!is_current_message(br#"{"t":"app","p":"chrome.exe"}"#));
        assert!(!is_current_message(br#"{"t":"sleep"}"#));
        assert!(!is_current_message(br#"{"t":"wake"}"#));
    }

    #[test]
    fn retry_preserves_order_and_only_expires_current() {
        let inner = Arc::new(Inner::default());
        let queue = MessageQueue {
            inner: inner.clone(),
        };
        queue.enqueue(br#"{"t":"app"}"#.to_vec());
        queue.enqueue(br#"{"t":"current"}"#.to_vec());
        let mut pending = VecDeque::new();
        assert!(inner.receive(&mut pending));
        for msg in &mut pending {
            msg.enqueued_at -= PENDING_TTL;
        }
        trim_pending(&mut pending);
        queue.enqueue(br#"{"t":"sleep"}"#.to_vec());
        assert!(inner.receive(&mut pending));
        assert_eq!(pending.len(), 2);
        assert_eq!(pending[0].data, br#"{"t":"app"}"#);
        assert_eq!(pending[1].data, br#"{"t":"sleep"}"#);
        drop(queue);
        assert!(!inner.receive(&mut VecDeque::new()));
    }
}
