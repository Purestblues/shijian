use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::{Arc, Condvar, Mutex};
use std::time::Duration;

#[derive(Clone, Default)]
pub struct Shutdown {
    flag: Arc<AtomicBool>,
    parent: Option<Box<Shutdown>>,
    wake: Arc<(Mutex<()>, Condvar)>,
}

impl Shutdown {
    pub fn new() -> Self {
        Self::default()
    }

    pub fn child(&self) -> Self {
        Self {
            flag: Arc::new(AtomicBool::new(false)),
            parent: Some(Box::new(self.clone())),
            wake: Arc::clone(&self.wake),
        }
    }

    pub fn request(&self) {
        let (lock, changed) = &*self.wake;
        let _guard = lock.lock().unwrap_or_else(|e| e.into_inner());
        self.flag.store(true, Ordering::Release);
        changed.notify_all();
    }

    pub fn is_requested(&self) -> bool {
        self.flag.load(Ordering::Acquire) || self.parent.as_ref().is_some_and(|p| p.is_requested())
    }

    pub fn wait_for(&self, total: Duration) -> bool {
        // 父子共享唤醒信号，但单个插件退出不能中断兄弟插件的等待。
        let (lock, changed) = &*self.wake;
        let guard = lock.lock().unwrap_or_else(|e| e.into_inner());
        let (_guard, _) = changed
            .wait_timeout_while(guard, total, |_| !self.is_requested())
            .unwrap_or_else(|e| e.into_inner());
        !self.is_requested()
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn shutdown_propagates_down_not_across() {
        let root = Shutdown::new();
        let first = root.child();
        let second = root.child();
        first.request();
        assert!(!first.wait_for(Duration::ZERO));
        assert!(root.wait_for(Duration::ZERO));
        assert!(second.wait_for(Duration::from_millis(1)));
        let worker = std::thread::spawn(move || second.wait_for(Duration::from_secs(2)));
        root.request();
        assert!(!worker.join().unwrap());
    }
}
