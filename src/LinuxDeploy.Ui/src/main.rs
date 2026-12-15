//! The window of LinuxDeploy. It shows what the engine tells it and passes
//! on what the user chooses; it decides nothing about the computer itself.
#![windows_subsystem = "windows"]

mod engine;
mod model;
mod pages;
mod parts;
mod system;
mod text;

use engine::{Engine, Inbox, Reply};
use model::{Answers, Group, Outcome, Pending, Report, Review, Work};
use serde_json::{Value, json};
use std::collections::{BTreeSet, HashMap};
use std::path::PathBuf;
use std::time::Duration;
use text::Texts;
use windows_reactor::*;

const TITLE: &str = "LinuxDeploy";

#[derive(Clone, Copy, PartialEq)]
enum Step {
    Check,
    Distribution,
    Account,
    Programs,
    Disk,
    Review,
    Install,
}

#[derive(Clone, Copy, PartialEq)]
enum Screen {
    Loading,
    Intro(usize),
    /// Changes of an earlier run come first: they are undone, or the
    /// installer is left to finish, before a new plan is made.
    Manage,
    Wizard,
}

/// What an answer of the engine is for.
enum Wait {
    Hello,
    Language,
    Check,
    Pending,
    Account,
    Programs,
    AddPrograms(String),
    Wifi,
    Review,
    Install,
    Undo,
    Other,
}

struct Window {
    texts: Texts,
    engine: Option<Engine>,
    inbox: Option<Inbox>,
    waits: HashMap<u64, Wait>,
    timer: Option<ComponentTimer>,
    logo: EncodedImage,

    screen: Screen,
    step: Step,
    simple: bool,
    practice: bool,
    profile: Option<String>,
    pending: Option<Pending>,
    report: Option<Report>,
    groups: Vec<Group>,
    /// Programs that were on the page before, so a list that is added later
    /// only ticks its own.
    known: BTreeSet<String>,
    file_note: Option<(bool, String)>,
    wifi: Option<String>,
    review: Option<Review>,
    answers: Answers,
    backup: bool,
    confirm: bool,
    error: Option<String>,
    work: Work,
    width: f64,
    /// Size and place the window opens with.
    opening: ((f64, f64), (i32, i32)),
}

#[derive(Clone)]
enum Message {
    Opened,
    Handle(isize),
    Engine(Vec<Reply>),
    Size(WindowSize),
    Intro(usize),
    IntroDone,
    ShowIntro,
    Simple(bool),
    Language(usize),
    Jump(Option<usize>),
    Back,
    Next,
    CheckAgain,
    User(String),
    Computer(String),
    Password(String),
    Confirm(String),
    Locale(Option<usize>),
    Zone(Option<usize>),
    Keyboard(Option<usize>),
    Mirror(Option<usize>),
    Desktop(usize),
    Profile(Option<bool>),
    Tick(String, Option<bool>),
    AddFile,
    File(Option<PathBuf>),
    Linux(f64),
    FileSystem(Option<usize>),
    Wifi(Option<bool>),
    Backup(Option<bool>),
    SavePlan,
    PlanPath(Option<PathBuf>),
    Cancel,
    Retry,
    RestartNow,
    RestartLater,
    OpenLogs,
    Details(bool),
    RemoveConfirmed(Option<bool>),
    Remove,
    Continue,
}

impl Window {
    fn t(&self, key: &str) -> String {
        self.texts.get(key)
    }

    fn steps(&self) -> Vec<Step> {
        let mut steps = vec![
            Step::Check,
            Step::Distribution,
            Step::Account,
            Step::Programs,
            Step::Disk,
            Step::Review,
            Step::Install,
        ];
        // Simple mode leaves out the step that only offers optional choices.
        if self.simple {
            steps.retain(|step| *step != Step::Distribution);
        }
        steps
    }

    fn position(&self) -> usize {
        self.steps().iter().position(|step| *step == self.step).unwrap_or(0)
    }

    /// True while leaving the page would abandon or repeat work.
    fn settled(&self) -> bool {
        let finished = matches!(self.work.result, Some((Outcome::Completed, _)));
        self.step == Step::Install && (self.work.busy || (finished && !self.practice))
    }

    fn ask(&mut self, what: &str, details: Value, wait: Wait) {
        if let Some(engine) = &mut self.engine {
            let id = engine.ask(what, details);
            self.waits.insert(id, wait);
        }
    }

    fn listen(&self, context: &ComponentContext<Self>) {
        if let Some(inbox) = self.inbox.clone() {
            _ = context.spawn_background(move |_| Message::Engine(inbox.wait()));
        }
    }

    /// Everything the engine words itself, in the language of now.
    fn refresh(&mut self) {
        self.ask("check", json!({}), Wait::Check);
        self.ask("programs", json!({}), Wait::Programs);
        self.ask("pending", json!({}), Wait::Pending);
        if self.step == Step::Review {
            self.ask("review", self.answers.to_json(), Wait::Review);
        }
    }

    fn go(&mut self, step: Step) {
        self.step = step;
        self.error = None;
        if step == Step::Review {
            self.ask("wifi", json!({}), Wait::Wifi);
            self.ask("review", self.answers.to_json(), Wait::Review);
        }
    }

    fn advance(&mut self) {
        let steps = self.steps();
        if let Some(next) = steps.get(self.position() + 1) {
            self.go(*next);
        }
    }

    fn next(&mut self) {
        self.error = None;
        match self.step {
            Step::Check => match &self.report {
                None => self.error = Some(self.t("Check_Error_Failed")),
                Some(report) if report.blocked => self.error = Some(self.t("Check_Error_Blocked")),
                Some(_) => self.advance(),
            },
            Step::Account => self.ask("account", self.answers.to_json(), Wait::Account),
            Step::Review if !self.backup => self.error = Some(self.t("Review_Error_Backup")),
            Step::Review => self.install(),
            _ => self.advance(),
        }
    }

    fn begin(&mut self) {
        let details = self.work.details;
        self.work = Work::new();
        self.work.details = details;
        self.work.busy = true;
        // Closing the window in the middle of a real run would only make the
        // engine undo everything.
        system::keep_open(!self.practice);
        if let Some(engine) = &self.engine {
            system::let_prompt_through(engine.process_id());
        }
    }

    fn install(&mut self) {
        self.go(Step::Install);
        self.begin();
        self.ask("install", self.answers.to_json(), Wait::Install);
    }

    fn end(&mut self, outcome: Outcome, message: String) {
        self.work.finish(outcome, message);
        system::keep_open(false);
    }

    fn take(&mut self, reply: Reply) {
        match reply {
            Reply::Event(event) => {
                if self.work.take(&event) {
                    system::keep_open(false);
                    self.confirm = false;
                    self.ask("pending", json!({}), Wait::Pending);
                }
            }
            Reply::Gone => {
                self.engine = None;
                self.inbox = None;
                self.error = Some(self.t("Install_Error_Worker"));
                if self.work.busy {
                    self.end(Outcome::Failed, self.t("Install_Error_Worker"));
                }
            }
            Reply::Answer(id, result) => {
                let wait = self.waits.remove(&id).unwrap_or(Wait::Other);
                match result {
                    Ok(value) => self.answered(wait, value),
                    Err(text) => self.refused(wait, text),
                }
            }
        }
    }

    fn answered(&mut self, wait: Wait, value: Value) {
        match wait {
            Wait::Hello => {
                let account = &value["account"];
                let text = |key: &str| account[key].as_str().unwrap_or_default().to_string();
                self.texts.set_language(value["language"].as_str().unwrap_or("en"));
                self.practice = value["practice"].as_bool().unwrap_or(true);
                self.profile = value["profile"].as_str().map(str::to_string);
                self.answers.profile = self.profile.is_some();
                self.answers.user = text("user");
                self.answers.computer = text("computer");
                self.answers.locale = model::position(&model::LOCALES, &text("locale"));
                self.answers.zone = model::position(&model::ZONES, &text("timezone"));
                self.answers.keyboard = model::position(&model::KEYBOARDS, &text("keyboard"));
                self.pending = Pending::read(&value["pending"]);
                self.screen = if self.pending.is_some() { Screen::Manage } else { Screen::Intro(0) };
                self.ask("check", json!({}), Wait::Check);
                self.ask("programs", json!({}), Wait::Programs);
            }
            Wait::Language => self.refresh(),
            Wait::Check => {
                let report = Report::read(&value);
                let disk = report.disk;
                self.answers.linux = if self.answers.linux == 0.0 { disk.default } else { self.answers.linux }
                    .clamp(disk.minimum, disk.maximum.max(disk.minimum));
                self.report = Some(report);
            }
            Wait::Pending => {
                let pending = Pending::read(&value);
                // After a removal the page still has to say how it went.
                if pending.is_some() || self.screen != Screen::Manage {
                    self.pending = pending;
                }
            }
            Wait::Account => self.advance(),
            Wait::Programs => {
                if let Some(error) = value["error"].as_str() {
                    self.file_note = Some((false, error.to_string()));
                }
                self.programs(&value);
            }
            Wait::AddPrograms(file) => {
                self.file_note = Some((true, self.texts.fill("Programs_File_Added", &[&file])));
                self.programs(&value);
            }
            Wait::Wifi => {
                self.wifi = value["name"].as_str().map(str::to_string);
                self.answers.wifi &= self.wifi.is_some();
            }
            Wait::Review => self.review = Some(Review::read(&value)),
            Wait::Install | Wait::Undo | Wait::Other => {}
        }
    }

    fn refused(&mut self, wait: Wait, text: String) {
        match wait {
            Wait::AddPrograms(_) => self.file_note = Some((false, text)),
            // Nothing was started, so there will be no result either.
            Wait::Install | Wait::Undo => self.end(Outcome::Cancelled, text),
            Wait::Check => self.report = None,
            _ => self.error = Some(text),
        }
    }

    fn programs(&mut self, value: &Value) {
        self.groups = model::read_groups(value);
        for program in self.groups.iter().flat_map(|group| &group.programs) {
            if self.known.insert(program.id.clone()) && program.selected {
                self.answers.programs.insert(program.id.clone());
            }
        }
    }
}

impl Component for Window {
    type Input = ();
    type Message = Message;

    fn create(_: &(), context: &ComponentContext<Self>) -> Self {
        let opening = system::fit(1080.0, 760.0);
        let mut window = Self {
            texts: Texts::new(),
            engine: None,
            inbox: None,
            waits: HashMap::new(),
            timer: None,
            logo: EncodedImage::new(include_bytes!("../../../docs/assets/icon.png").to_vec()),
            screen: Screen::Loading,
            step: Step::Check,
            simple: true,
            practice: true,
            profile: None,
            pending: None,
            report: None,
            groups: Vec::new(),
            known: BTreeSet::new(),
            file_note: None,
            wifi: None,
            review: None,
            answers: Answers::default(),
            backup: false,
            confirm: false,
            error: None,
            work: Work::new(),
            width: opening.0.0,
            opening,
        };
        match Engine::start() {
            Ok((engine, inbox)) => {
                window.engine = Some(engine);
                window.inbox = Some(inbox);
                window.listen(context);
                window.timer = Some(context.set_timeout(Duration::ZERO, Message::Opened));
            }
            Err(error) => window.error = Some(format!("LinuxDeploy.Engine.exe: {error}")),
        }
        window
    }

    fn update(&mut self, message: Message, context: &ComponentContext<Self>) {
        match message {
            // The window has to exist before its handle can be asked for.
            Message::Opened => {
                let there = context.run_window(|window| {
                    system::guard(window.as_raw());
                    Message::Handle(window.as_raw() as isize)
                });
                if !there {
                    self.timer = Some(context.set_timeout(Duration::from_millis(30), Message::Opened));
                }
            }
            Message::Handle(window) => {
                self.timer = None;
                self.ask("hello", json!({ "window": window }), Wait::Hello);
            }
            Message::Engine(replies) => {
                for reply in replies {
                    self.take(reply);
                }
                self.listen(context);
            }
            Message::Size(size) => self.width = size.width,
            Message::Intro(page) => self.screen = Screen::Intro(page),
            Message::IntroDone => {
                self.screen = Screen::Wizard;
                if !self.steps().contains(&self.step) {
                    self.go(Step::Check);
                }
            }
            Message::ShowIntro => self.screen = Screen::Intro(0),
            Message::Simple(simple) => self.simple = simple,
            Message::Language(index) => {
                let code = text::LANGUAGES[index.min(2)].0;
                if index != self.texts.language() {
                    self.texts.set_language(code);
                    self.error = None;
                    self.ask("language", json!({ "code": code }), Wait::Language);
                }
            }
            Message::Jump(target) => {
                if let Some(index) = target.filter(|index| *index < self.position() && !self.settled()) {
                    self.go(self.steps()[index]);
                }
            }
            Message::Back => {
                let position = self.position();
                if position > 0 && !self.settled() {
                    self.go(self.steps()[position - 1]);
                }
            }
            Message::Next => self.next(),
            Message::CheckAgain => {
                self.error = None;
                self.ask("check", json!({ "again": true }), Wait::Check);
            }
            Message::User(value) => self.answers.user = value,
            Message::Computer(value) => self.answers.computer = value,
            Message::Password(value) => self.answers.password = value,
            Message::Confirm(value) => self.answers.confirm = value,
            Message::Locale(index) => self.answers.locale = index.unwrap_or(self.answers.locale),
            Message::Zone(index) => self.answers.zone = index.unwrap_or(self.answers.zone),
            Message::Keyboard(index) => self.answers.keyboard = index.unwrap_or(self.answers.keyboard),
            Message::Mirror(index) => self.answers.mirror = index.unwrap_or(self.answers.mirror),
            Message::Desktop(index) => self.answers.desktop = index,
            Message::Profile(on) => self.answers.profile = on == Some(true),
            Message::Tick(id, Some(true)) => {
                self.answers.programs.insert(id);
            }
            Message::Tick(id, _) => {
                self.answers.programs.remove(&id);
            }
            Message::AddFile => {
                _ = windows_pickers::OpenFilePicker::new()
                    .title(self.t("Programs_Add"))
                    .filter_extensions("JSON", ["json"])
                    .request(context, |result| Message::File(result.ok().flatten()));
            }
            Message::File(path) => {
                if let Some(path) = path {
                    let name = path.file_name().map(|name| name.to_string_lossy().into_owned()).unwrap_or_default();
                    self.ask("add-programs", json!({ "path": path.to_string_lossy() }), Wait::AddPrograms(name));
                }
            }
            Message::Linux(size) => self.answers.linux = size,
            Message::FileSystem(index) => self.answers.file_system = index.unwrap_or(self.answers.file_system),
            Message::Wifi(on) => self.answers.wifi = on == Some(true),
            Message::Backup(on) => {
                self.backup = on == Some(true);
                self.error = None;
            }
            Message::SavePlan => {
                _ = windows_pickers::SaveFilePicker::new()
                    .title(self.t("Review_SavePlan"))
                    .filter_extensions("Text", ["txt"])
                    .request(context, |result| Message::PlanPath(result.ok().flatten()));
            }
            Message::PlanPath(path) => {
                if let Some(path) = path {
                    let path = if path.extension().is_none() { path.with_extension("txt") } else { path };
                    let mut details = self.answers.to_json();
                    details["path"] = path.to_string_lossy().into();
                    self.ask("save-plan", details, Wait::Other);
                }
            }
            Message::Cancel => {
                self.work.cancelling = true;
                self.ask("cancel", json!({}), Wait::Other);
            }
            Message::Retry => self.install(),
            Message::RestartNow => self.ask("restart", json!({}), Wait::Other),
            Message::RestartLater => self.work.later = true,
            Message::OpenLogs => self.ask("open-logs", json!({}), Wait::Other),
            Message::Details(open) => self.work.details = open,
            Message::RemoveConfirmed(on) => {
                self.confirm = on == Some(true);
                self.error = None;
            }
            Message::Remove if !self.confirm => self.error = Some(self.t("Manage_Error_Confirm")),
            Message::Remove => {
                self.error = None;
                self.begin();
                self.ask("undo", json!({}), Wait::Undo);
            }
            Message::Continue => {
                self.work = Work::new();
                self.pending = None;
                self.screen = Screen::Intro(0);
                self.ask("check", json!({ "again": true }), Wait::Check);
            }
        }
    }

    fn view(&self, _: &(), context: &mut ViewContext<Self>) -> View {
        context.window_title(TITLE);
        let ((width, height), (x, y)) = self.opening;
        context.window_visuals(
            WindowVisuals::new()
                .backdrop(SystemBackdrop::Mica)
                .client_size(width, height)
                .initial_position(ScreenPoint::new(x, y))
                .constraints(WindowConstraints {
                    min_width: Some(width.min(640.0)),
                    min_height: Some(height.min(520.0)),
                    ..Default::default()
                }),
        );
        context.on_window_size(context.callback(Message::Size));
        self.show(context)
    }
}

fn main() {
    if system::is_first(TITLE) {
        App::run_component::<Window>(()).expect("the window opens");
    }
}
