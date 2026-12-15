//! What the window knows: the engine's answers and the user's own.

use serde_json::{Value, json};
use std::collections::BTreeSet;

pub const LOCALES: [&str; 3] = ["en_US", "ko_KR", "ja_JP"];
pub const ZONES: [&str; 3] = ["Asia/Seoul", "Asia/Tokyo", "UTC"];
pub const KEYBOARDS: [&str; 3] = ["us", "kr", "jp"];
pub const DESKTOPS: [&str; 4] = ["plasma", "gnome", "hyprland", "none"];
pub const MIRRORS: [&str; 4] = ["auto", "kr", "jp", "world"];
pub const FILE_SYSTEMS: [&str; 2] = ["ext4", "btrfs"];

fn text(value: &Value, key: &str) -> String {
    value[key].as_str().unwrap_or_default().to_string()
}

fn list<T>(value: &Value, key: &str, read: impl Fn(&Value) -> T) -> Vec<T> {
    value[key].as_array().map(|items| items.iter().map(read).collect()).unwrap_or_default()
}

/// Where a code stands in a list; the first entry for an unknown one.
pub fn position(list: &[&str], code: &str) -> usize {
    list.iter().position(|item| *item == code).unwrap_or(0)
}

#[derive(Clone, Copy, PartialEq)]
pub enum Status {
    Pass,
    Warning,
    Blocked,
}

pub struct Check {
    pub name: String,
    pub detail: String,
    pub help: String,
    pub term: String,
    pub who: String,
    pub status: Status,
}

/// Sizes in GiB.
#[derive(Clone, Copy)]
pub struct Disk {
    pub windows: f64,
    pub free: f64,
    pub boot: f64,
    pub minimum: f64,
    pub maximum: f64,
    pub default: f64,
    pub step: f64,
}

/// A part of the computer and what to expect from it in Linux.
pub struct Part {
    pub kind: String,
    pub name: String,
    pub note: String,
    pub text: String,
    pub status: String,
}

pub struct Report {
    pub title: String,
    pub subtitle: String,
    pub blocked: bool,
    pub checks: Vec<Check>,
    pub hardware: Vec<Part>,
    pub disk: Disk,
}

impl Report {
    pub fn read(value: &Value) -> Self {
        let disk = &value["disk"];
        let size = |key: &str| disk[key].as_f64().unwrap_or_default();
        Self {
            title: text(value, "title"),
            subtitle: text(value, "subtitle"),
            blocked: value["blocked"].as_bool().unwrap_or(true),
            checks: list(value, "checks", |check| Check {
                name: text(check, "name"),
                detail: text(check, "detail"),
                help: text(check, "help"),
                term: text(check, "term"),
                who: text(check, "who"),
                status: match check["status"].as_str() {
                    Some("pass") => Status::Pass,
                    Some("warning") => Status::Warning,
                    _ => Status::Blocked,
                },
            }),
            hardware: list(value, "hardware", |part| Part {
                kind: text(part, "kind"),
                name: text(part, "name"),
                note: text(part, "note"),
                text: text(part, "text"),
                status: text(part, "status"),
            }),
            disk: Disk {
                windows: size("windows"),
                free: size("free"),
                boot: size("boot"),
                minimum: size("minimum"),
                maximum: size("maximum"),
                default: size("default"),
                step: size("step").max(1.0),
            },
        }
    }
}

pub struct Program {
    pub id: String,
    pub name: String,
    pub about: String,
    pub selected: bool,
    pub needs_desktop: bool,
}

pub struct Group {
    pub name: String,
    pub about: String,
    pub programs: Vec<Program>,
}

pub fn read_groups(value: &Value) -> Vec<Group> {
    list(value, "groups", |group| Group {
        name: text(group, "name"),
        about: text(group, "about"),
        programs: list(group, "programs", |program| Program {
            id: text(program, "id"),
            name: text(program, "name"),
            about: text(program, "about"),
            selected: program["selected"].as_bool().unwrap_or_default(),
            needs_desktop: program["needsDesktop"].as_bool().unwrap_or_default(),
        }),
    })
}

pub struct Review {
    pub choices: Vec<(String, String)>,
    pub changes: Vec<String>,
}

impl Review {
    pub fn read(value: &Value) -> Self {
        let part = |row: &Value, index: usize| row[index].as_str().unwrap_or_default().to_string();
        Self {
            choices: list(value, "choices", |row| (part(row, 0), part(row, 1))),
            changes: list(value, "changes", |line| line.as_str().unwrap_or_default().to_string()),
        }
    }
}

/// Changes of an earlier run that are still in place.
pub struct Pending {
    pub status: String,
    pub changes: Vec<String>,
}

impl Pending {
    pub fn read(value: &Value) -> Option<Self> {
        value.is_object().then(|| Self {
            status: text(value, "status"),
            changes: list(value, "changes", |line| line.as_str().unwrap_or_default().to_string()),
        })
    }
}

/// What the user chose. No Debug on purpose: it holds the password.
#[derive(Default)]
pub struct Answers {
    pub user: String,
    pub computer: String,
    pub password: String,
    pub confirm: String,
    pub locale: usize,
    pub zone: usize,
    pub keyboard: usize,
    pub desktop: usize,
    pub profile: bool,
    pub mirror: usize,
    pub programs: BTreeSet<String>,
    pub linux: f64,
    pub file_system: usize,
    pub wifi: bool,
}

impl Answers {
    pub fn to_json(&self) -> Value {
        json!({
            "user": self.user,
            "computer": self.computer,
            "password": self.password,
            "confirm": self.confirm,
            "locale": LOCALES[self.locale],
            "timezone": ZONES[self.zone],
            "keyboard": KEYBOARDS[self.keyboard],
            "desktop": DESKTOPS[self.desktop],
            "profile": self.profile,
            "mirror": MIRRORS[self.mirror],
            "programs": self.programs,
            "linux": self.linux,
            "filesystem": FILE_SYSTEMS[self.file_system],
            "wifi": self.wifi,
        })
    }
}

#[derive(Clone, Copy, PartialEq)]
pub enum StageState {
    Waiting,
    Running,
    Done,
    Skipped,
    Failed,
}

pub struct Stage {
    pub id: &'static str,
    pub text: &'static str,
    pub state: StageState,
    /// 0 to 1, or nothing when it is not known.
    pub fraction: Option<f64>,
    pub detail: String,
}

#[derive(Clone, Copy, PartialEq)]
pub enum Outcome {
    Completed,
    Cancelled,
    RolledBack,
    Failed,
}

/// An installation or a removal, under way or finished.
pub struct Work {
    pub stages: Vec<Stage>,
    pub busy: bool,
    pub cancelling: bool,
    pub result: Option<(Outcome, String)>,
    pub log: String,
    pub details: bool,
    pub later: bool,
}

/// The technical log on the page stops growing here; the file has it all.
const LONGEST_LOG: usize = 200_000;

impl Work {
    pub fn new() -> Self {
        let stages = [
            ("download", "Stage_Download"),
            ("verify", "Stage_Verify"),
            ("prepare", "Stage_Prepare"),
            ("shrink", "Stage_Shrink"),
            ("partitions", "Stage_Partitions"),
            ("files", "Stage_Files"),
            ("boot-entry", "Stage_BootEntry"),
            ("restart", "Stage_Restart"),
        ];
        Self {
            stages: stages
                .into_iter()
                .map(|(id, text)| Stage { id, text, state: StageState::Waiting, fraction: None, detail: String::new() })
                .collect(),
            busy: false,
            cancelling: false,
            result: None,
            log: String::new(),
            details: false,
            later: false,
        }
    }

    /// Takes in one event. True when it was the end.
    pub fn take(&mut self, event: &Value) -> bool {
        let name = event["stage"].as_str().unwrap_or_default();
        let stage = self.stages.iter_mut().find(|stage| stage.id == name);
        match event["event"].as_str() {
            Some("stage") => {
                if let Some(stage) = stage {
                    stage.state = match event["state"].as_str() {
                        Some("running") => StageState::Running,
                        Some("done") => StageState::Done,
                        Some("skipped") => StageState::Skipped,
                        Some("failed") => StageState::Failed,
                        _ => StageState::Waiting,
                    };
                }
            }
            Some("progress") => {
                if let Some(stage) = stage {
                    stage.fraction = event["fraction"].as_f64().filter(|fraction| *fraction >= 0.0);
                    stage.detail = text(event, "detail");
                }
            }
            Some("log") if self.log.len() < LONGEST_LOG => {
                self.log.push_str(event["line"].as_str().unwrap_or_default());
                self.log.push('\n');
            }
            Some("result") => {
                let outcome = match event["outcome"].as_str() {
                    Some("completed") => Outcome::Completed,
                    Some("cancelled") => Outcome::Cancelled,
                    Some("rolledback") => Outcome::RolledBack,
                    _ => Outcome::Failed,
                };
                self.finish(outcome, text(event, "message"));
                return true;
            }
            _ => {}
        }
        false
    }

    pub fn finish(&mut self, outcome: Outcome, message: String) {
        self.busy = false;
        self.cancelling = false;
        self.result = Some((outcome, message));
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn events_move_the_stages() {
        let mut work = Work::new();
        work.busy = true;
        assert!(!work.take(&json!({"event": "stage", "stage": "shrink", "state": "running"})));
        assert!(!work.take(&json!({"event": "progress", "stage": "shrink", "fraction": -1, "detail": null})));
        assert!(!work.take(&json!({"event": "log", "line": "one"})));
        let shrink = work.stages.iter().find(|stage| stage.id == "shrink").unwrap();
        assert!(shrink.state == StageState::Running && shrink.fraction.is_none());
        assert_eq!(work.log, "one\n");
        assert!(work.take(&json!({"event": "result", "outcome": "rolledback", "message": "why"})));
        assert!(!work.busy && work.result == Some((Outcome::RolledBack, "why".into())));
    }

    #[test]
    fn an_unknown_result_is_a_failure() {
        let mut work = Work::new();
        work.take(&json!({"event": "result"}));
        assert!(matches!(work.result, Some((Outcome::Failed, _))));
    }

    #[test]
    fn a_report_without_answers_blocks() {
        assert!(Report::read(&json!({})).blocked);
    }
}
