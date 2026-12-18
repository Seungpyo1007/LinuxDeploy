//! The few things the window asks Windows for directly.

use std::ffi::c_void;
use std::sync::atomic::{AtomicBool, Ordering};

type Handle = *mut c_void;
type SubclassProcedure = unsafe extern "system" fn(Handle, u32, usize, isize, usize, usize) -> isize;

#[link(name = "user32")]
unsafe extern "system" {
    fn AllowSetForegroundWindow(process: u32) -> i32;
    fn FindWindowW(class: *const u16, title: *const u16) -> Handle;
    fn SetForegroundWindow(window: Handle) -> i32;
    fn SystemParametersInfoW(action: u32, first: u32, data: *mut c_void, change: u32) -> i32;
    fn GetDpiForSystem() -> u32;
}

#[link(name = "comctl32")]
unsafe extern "system" {
    fn SetWindowSubclass(window: Handle, procedure: SubclassProcedure, id: usize, data: usize) -> i32;
    fn DefSubclassProc(window: Handle, message: u32, first: usize, second: isize) -> isize;
}

#[link(name = "kernel32")]
unsafe extern "system" {
    fn CreateMutexW(attributes: *const c_void, owned: i32, name: *const u16) -> Handle;
    fn GetLastError() -> u32;
}

const SPI_GETWORKAREA: u32 = 0x0030;
const WM_CLOSE: u32 = 0x0010;
const ERROR_ALREADY_EXISTS: u32 = 183;

/// While this is set the window does not close: the disk is being changed.
static STAY_OPEN: AtomicBool = AtomicBool::new(false);

fn wide(text: &str) -> Vec<u16> {
    text.encode_utf16().chain(Some(0)).collect()
}

/// True for the first copy of the program. Another one brings the first to
/// the front instead.
pub fn is_first(title: &str) -> bool {
    let name = wide("LinuxDeploy.Window");
    // The handle is kept until the program ends, which releases it.
    let exists = unsafe {
        let mutex = CreateMutexW(std::ptr::null(), 1, name.as_ptr());
        !mutex.is_null() && GetLastError() == ERROR_ALREADY_EXISTS
    };
    if exists {
        let title = wide(title);
        unsafe {
            let window = FindWindowW(std::ptr::null(), title.as_ptr());
            if !window.is_null() {
                SetForegroundWindow(window);
            }
        }
    }
    !exists
}

/// Where a window of this size goes: its size without the frame, and the
/// place of its corner in pixels. A tablet screen is often 1280 by 800 once
/// Windows has scaled it, and the buttons at the bottom must not end up
/// behind the taskbar there.
pub fn fit(width: f64, height: f64) -> ((f64, f64), (i32, i32)) {
    let mut area = [0i32; 4];
    let (found, dpi) =
        unsafe { (SystemParametersInfoW(SPI_GETWORKAREA, 0, area.as_mut_ptr().cast(), 0) != 0, GetDpiForSystem()) };
    if !found {
        return ((width, height), (0, 0));
    }
    fit_into(area, f64::from(dpi) / 96.0, width, height)
}

fn fit_into([left, top, right, bottom]: [i32; 4], scale: f64, width: f64, height: f64) -> ((f64, f64), (i32, i32)) {
    /// Room for the frame on all sides together.
    const FRAME: f64 = 16.0;
    let (wide, high) = (f64::from(right - left) / scale, f64::from(bottom - top) / scale);
    let (width, height) = (width.min(wide - FRAME).max(320.0), height.min(high - FRAME).max(320.0));
    let middle = |start: i32, room: f64, size: f64| start + (((room - size - FRAME) / 2.0).max(0.0) * scale) as i32;
    ((width, height), (middle(left, wide, width), middle(top, high, height)))
}

/// Lets the engine bring up the administrator prompt in front of the window.
pub fn let_prompt_through(process: u32) {
    unsafe { AllowSetForegroundWindow(process) };
}

pub fn keep_open(keep: bool) {
    STAY_OPEN.store(keep, Ordering::Relaxed);
}

unsafe extern "system" fn watch(
    window: Handle,
    message: u32,
    first: usize,
    second: isize,
    _: usize,
    _: usize,
) -> isize {
    if message == WM_CLOSE && STAY_OPEN.load(Ordering::Relaxed) {
        return 0;
    }
    unsafe { DefSubclassProc(window, message, first, second) }
}

/// Makes `keep_open` work for a window. Called once, on the window's thread.
pub fn guard(window: Handle) {
    unsafe { SetWindowSubclass(window, watch, 1, 0) };
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn the_window_stays_above_the_taskbar() {
        let ((width, height), (x, y)) = fit_into([0, 0, 1280, 752], 1.0, 1080.0, 760.0);
        assert!(width == 1080.0 && height == 736.0 && x == 92 && y == 0);
        // 2560 by 1600 at 200 % is as small as that.
        let ((_, height), _) = fit_into([0, 0, 2560, 1504], 2.0, 1080.0, 760.0);
        assert_eq!(height, 736.0);
    }

    #[test]
    fn a_large_screen_gets_the_usual_size_in_the_middle() {
        assert_eq!(fit_into([0, 0, 2560, 1400], 1.0, 1080.0, 760.0), ((1080.0, 760.0), (732, 312)));
    }
}
