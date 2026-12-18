//! What each screen looks like. Nothing here changes anything; clicks turn
//! into messages that main.rs takes.

use crate::model::{self, Outcome, StageState, Status};
use crate::parts::*;
use crate::{Message, Screen, Step, Window, text};
use std::rc::Rc;
use windows_reactor::*;

type Context = ViewContext<Window>;

const INTRO_PAGES: usize = 5;

/// Below this width the list of steps shrinks to its icons.
const NARROW: f64 = 840.0;

/// Width of the list of steps.
const PANE: f64 = 232.0;

fn glyph(code: &str) -> FontIcon {
    FontIcon::new().glyph(code).font_size(16.0)
}

fn gib(size: f64) -> String {
    let rounded = (size * 10.0).round() / 10.0;
    format!("{rounded}")
}

impl Window {
    pub fn show(&self, context: &mut Context) -> View {
        let content = match self.screen {
            Screen::Loading => self.loading(),
            Screen::Intro(index) => self.intro(index, context),
            Screen::Manage => self.manage(context),
            Screen::Wizard => self.wizard(context),
        };
        let mut tools: Vec<View> = Vec::new();
        if self.screen != Screen::Loading && !self.work.busy {
            if self.screen == Screen::Wizard && !self.settled() {
                tools.push(
                    Button::new()
                        .style(ButtonStyle::Subtle)
                        .automation_name(self.t("Button_Intro"))
                        .on_click(context.message(Message::ShowIntro))
                        .content(glyph("\u{E897}"))
                        .into(),
                );
            }
            tools.push(
                ComboBox::new()
                    .items_source(text::LANGUAGES.map(|(_, name)| name))
                    .selected_index(Some(self.texts.language()))
                    .width(112.0)
                    .automation_name(self.t("Language_Label"))
                    .on_selection_changed(
                        context.callback(|index: Option<usize>| Message::Language(index.unwrap_or(usize::MAX))),
                    )
                    .into(),
            );
        }
        Grid::new()
            .rows([GridLength::Auto, GridLength::STAR])
            .children((
                TitleBar::new()
                    .title("LinuxDeploy")
                    .right_header(StackPanel::new().orientation(Orientation::Horizontal).spacing(8.0).children(tools)),
                Border::new().grid_row(1).content(content),
            ))
            .into()
    }

    fn loading(&self) -> View {
        let content: View = match &self.error {
            Some(error) => notice(InfoBarSeverity::Error, "LinuxDeploy".into(), error.clone()).into(),
            None => ProgressRing::new().is_active(true).is_indeterminate(true).width(40.0).height(40.0).into(),
        };
        Border::new()
            .horizontal_alignment(HorizontalAlignment::Center)
            .vertical_alignment(VerticalAlignment::Center)
            .content(content)
            .into()
    }

    fn button(&self, key: &str, style: ButtonStyle, enabled: bool, message: Message, context: &Context) -> Button {
        Button::new()
            .style(style)
            .min_width(112.0)
            .is_enabled(enabled)
            .on_click(context.message(message))
            .content(self.t(key))
    }

    fn footer(&self, buttons: Vec<View>) -> Border {
        Border::new().padding(Thickness::new(36.0, 12.0, 36.0, 18.0)).grid_row(1).content(
            Grid::new().columns([GridLength::STAR, GridLength::Auto]).column_spacing(16.0).children((
                TextBlock::new()
                    .text(self.error.clone().unwrap_or_default())
                    .foreground(ThemeBrush::SystemCritical)
                    .text_wrapping(TextWrapping::Wrap)
                    .text_alignment(TextAlignment::Right)
                    .vertical_alignment(VerticalAlignment::Center)
                    .automation_live_setting(AutomationLiveSetting::Assertive),
                StackPanel::new().orientation(Orientation::Horizontal).spacing(8.0).grid_column(1).children(buttons),
            )),
        )
    }

    fn combo(
        &self,
        name: String,
        items: Vec<String>,
        selected: usize,
        message: impl Fn(Option<usize>) -> Message + 'static,
        context: &Context,
    ) -> ComboBox {
        ComboBox::new()
            .items_source(items)
            .selected_index(Some(selected))
            .automation_name(name)
            .on_selection_changed(context.callback(message))
            .width(200.0)
    }

    fn tick(
        &self,
        name: String,
        about: String,
        on: bool,
        message: impl Fn(Option<bool>) -> Message + 'static,
        context: &Context,
    ) -> Border {
        card(
            CheckBox::new()
                .is_checked(on)
                .automation_name(name.clone())
                .automation_help_text(about.clone())
                .horizontal_alignment(HorizontalAlignment::Stretch)
                .margin(Thickness::new(14.0, 8.0, 14.0, 10.0))
                .on_is_checked_changed(context.callback(message))
                .content(label(name, about)),
        )
    }

    fn pick(&self, group: &str, name: String, about: String, on: bool, message: Message, context: &Context) -> Border {
        card(
            RadioButton::new()
                .group_name(group)
                .is_checked(on)
                .automation_name(name.clone())
                .automation_help_text(about.clone())
                .horizontal_alignment(HorizontalAlignment::Stretch)
                .margin(Thickness::new(14.0, 8.0, 14.0, 10.0))
                .on_checked(context.callback(move |_: Option<bool>| message.clone()))
                .content(label(name, about)),
        )
    }

    // ---- introduction ----------------------------------------------------

    fn intro(&self, index: usize, context: &Context) -> View {
        let last = index + 1 == INTRO_PAGES;
        let (title, subtitle) = match index {
            0 => ("Welcome_Title", "Welcome_Sub"),
            1 => ("Intro1_Title", "Intro1_Text"),
            2 => ("Intro2_Title", "Intro2_Text"),
            3 => ("Intro3_Title", "Intro3_Text"),
            _ => ("Mode_Title", "Mode_Sub"),
        };
        let content: View = match index {
            0 => Image::new()
                .source_data(self.logo.clone())
                .width(140.0)
                .height(140.0)
                .margin(Thickness::new(0.0, 24.0, 0.0, 0.0))
                .into(),
            1 => {
                let system = |code: &str, name: &str, about: String| {
                    padded(StackPanel::new().orientation(Orientation::Horizontal).spacing(16.0).children((
                        glyph(code).font_size(28.0).vertical_alignment(VerticalAlignment::Center),
                        label(name.to_string(), about),
                    )))
                };
                StackPanel::new()
                    .children((
                        heading(self.t("Intro1_Label")),
                        tiles(
                            vec![
                                system("\u{E756}", "Linux", self.t("Intro1_Linux")),
                                system("\u{E7F8}", "Windows", self.t("Intro1_Windows")),
                            ],
                            2,
                        ),
                    ))
                    .into()
            }
            2 => StackPanel::new()
                .children((
                    heading(self.t("Intro2_Now")),
                    self.bar(vec![(1.0, self.t("Intro2_Windows"), false)]),
                    heading(self.t("Intro2_After")),
                    self.bar(vec![(7.0, self.t("Intro2_Windows"), false), (3.0, "Linux".into(), true)]),
                ))
                .into(),
            3 => {
                let step = |number: usize| {
                    padded(Grid::new().columns([GridLength::Auto, GridLength::STAR]).column_spacing(16.0).children((
                        strong(number.to_string()).font_size(20.0).foreground(ThemeBrush::AccentText),
                        Border::new().grid_column(1).content(label(
                            self.t(&format!("Intro3_Step{number}")),
                            self.t(&format!("Intro3_Step{number}_Detail")),
                        )),
                    )))
                    .into()
                };
                let info = notice(InfoBarSeverity::Informational, String::new(), self.t("Intro3_Notice"));
                column(vec![step(1), step(2), step(3), info.into()]).into()
            }
            _ => column(vec![
                self.pick(
                    "mode",
                    format!("{} ({})", self.t("Mode_Simple"), self.t("Mode_Recommended")),
                    self.t("Mode_Simple_Desc"),
                    self.simple,
                    Message::Simple(true),
                    context,
                )
                .into(),
                self.pick(
                    "mode",
                    self.t("Mode_Advanced"),
                    self.t("Mode_Advanced_Desc"),
                    !self.simple,
                    Message::Simple(false),
                    context,
                )
                .into(),
            ])
            .into(),
        };

        let mut buttons: Vec<View> = Vec::new();
        if !last {
            buttons.push(
                self.button("Intro_Skip", ButtonStyle::Subtle, true, Message::Intro(INTRO_PAGES - 1), context).into(),
            );
        }
        buttons.push(
            self.button(
                "Button_Back",
                ButtonStyle::Default,
                index > 0,
                Message::Intro(index.saturating_sub(1)),
                context,
            )
            .into(),
        );
        buttons.push(if last {
            self.button("Button_Start", ButtonStyle::Accent, true, Message::IntroDone, context).into()
        } else {
            self.button("Button_Next", ButtonStyle::Accent, true, Message::Intro(index + 1), context).into()
        });
        Grid::new()
            .rows([GridLength::STAR, GridLength::Auto])
            .children((
                page(format!("intro{index}"), self.t(title), self.t(subtitle), true, self.width, content),
                self.footer(buttons),
            ))
            .into()
    }

    /// The disk as a bar; each part has its share, its text and whether it
    /// is Linux's.
    fn bar(&self, parts: Vec<(f64, String, bool)>) -> View {
        let columns: Vec<GridLength> = parts.iter().map(|(share, _, _)| GridLength::Star(share.max(0.01))).collect();
        let children: Vec<View> = parts
            .into_iter()
            .enumerate()
            .map(|(index, (_, name, linux))| {
                let text = strong(name)
                    .font_size(12.0)
                    .text_trimming(TextTrimming::CharacterEllipsis)
                    .text_wrapping(TextWrapping::NoWrap);
                let part = Border::new()
                    .height(40.0)
                    .padding(Thickness::new(12.0, 0.0, 12.0, 0.0))
                    .corner_radius(CornerRadius::uniform(4.0))
                    .grid_column(index as i32);
                if linux {
                    // White on the accent in light mode, black on it in dark mode.
                    part.background(ThemeBrush::Accent)
                        .content(
                            text.foreground(ThemeBrush::SolidBackground).vertical_alignment(VerticalAlignment::Center),
                        )
                        .into()
                } else {
                    part.background(ThemeBrush::CardBackground)
                        .border_brush(ThemeBrush::CardStroke)
                        .border_thickness(1.0)
                        .content(text.vertical_alignment(VerticalAlignment::Center))
                        .into()
                }
            })
            .collect();
        Grid::new().columns(columns).column_spacing(3.0).children(children).into()
    }

    // ---- the wizard ------------------------------------------------------

    fn wizard(&self, context: &Context) -> View {
        let steps = self.steps();
        let position = self.position();
        let items: Vec<View> = steps
            .iter()
            .enumerate()
            .map(|(index, step)| {
                let (name, icon) = match step {
                    Step::Check => ("Step_Check", Symbol::Accept),
                    Step::Distribution => ("Step_Distribution", Symbol::World),
                    Step::Account => ("Step_Setup", Symbol::Contact),
                    Step::Programs => ("Step_Programs", Symbol::AllApps),
                    Step::Disk => ("Step_Disk", Symbol::MapDrive),
                    Step::Review => ("Step_Review", Symbol::List),
                    Step::Install => ("Step_Install", Symbol::Download),
                };
                // Steps ahead are reached with Next, which checks the answers.
                NavigationViewItem::new()
                    .tag(index.to_string())
                    .icon(icon)
                    .is_selected(index == position)
                    .selects_on_invoked(index <= position && !self.settled())
                    .opacity(if index > position { 0.5 } else { 1.0 })
                    .content(self.t(name))
                    .into()
            })
            .collect();

        let mut buttons: Vec<View> = Vec::new();
        if self.step != Step::Install || !self.settled() {
            let back = position > 0 && !self.settled();
            buttons.push(self.button("Button_Back", ButtonStyle::Default, back, Message::Back, context).into());
        }
        if self.step != Step::Install {
            let key = if self.step == Step::Review { "Button_Install" } else { "Button_Next" };
            buttons.push(self.button(key, ButtonStyle::Accent, true, Message::Next, context).into());
        }

        let wide = self.width > NARROW;
        NavigationView::new()
            .pane_display_mode(if wide {
                NavigationViewPaneDisplayMode::Left
            } else {
                NavigationViewPaneDisplayMode::LeftCompact
            })
            .open_pane_length(PANE)
            .is_pane_open(wide)
            .is_pane_toggle_button_visible(false)
            .is_settings_visible(false)
            .is_back_button_visible(NavigationViewBackButtonVisible::Collapsed)
            .menu_items(items)
            .on_selected_tag_changed(
                context.callback(|tag: Option<Rc<str>>| Message::Jump(tag.and_then(|tag| tag.parse().ok()))),
            )
            .content(
                Grid::new()
                    .rows([GridLength::STAR, GridLength::Auto])
                    .children((self.step_page(context), self.footer(buttons))),
            )
            .into()
    }

    fn step_page(&self, context: &Context) -> View {
        let (key, title, subtitle, content) = match self.step {
            Step::Check => match &self.report {
                Some(report) => ("check", report.title.clone(), report.subtitle.clone(), self.check(context)),
                None => ("check", self.t("Check_Title_Failed"), String::new(), self.check_again(context)),
            },
            Step::Distribution => ("dist", self.t("Dist_Title"), self.t("Dist_Subtitle"), self.distribution(context)),
            Step::Account => ("account", self.t("Setup_Title"), self.t("Setup_Subtitle"), self.account(context)),
            Step::Programs => {
                ("programs", self.t("Programs_Title"), self.t("Programs_Subtitle"), self.programs_page(context))
            }
            Step::Disk => ("disk", self.t("Disk_Title"), self.t("Disk_Subtitle"), self.disk(context)),
            Step::Review => ("review", self.t("Review_Title"), self.t("Review_Subtitle"), self.review_page(context)),
            Step::Install => {
                ("install", self.t("Install_Title"), self.t("Install_Subtitle"), self.install_page(context))
            }
        };
        page(key.into(), title, subtitle, false, self.width - if self.width > NARROW { PANE } else { 48.0 }, content)
    }

    fn check_again(&self, context: &Context) -> View {
        self.button("Button_CheckAgain", ButtonStyle::Default, true, Message::CheckAgain, context)
            .margin(Thickness::new(0.0, 20.0, 0.0, 0.0))
            .into()
    }

    fn check(&self, context: &Context) -> View {
        let Some(report) = &self.report else { return self.check_again(context) };
        let mut children: Vec<View> = Vec::new();
        let (attention, passed): (Vec<_>, Vec<_>) =
            report.checks.iter().partition(|check| check.status != Status::Pass);
        if !attention.is_empty() {
            children.push(heading(self.t("Check_NeedsLook")).into());
        }
        for check in attention {
            let (code, brush) = if check.status == Status::Blocked {
                ("\u{EA39}", ThemeBrush::SystemCritical)
            } else {
                ("\u{E946}", ThemeBrush::AccentText)
            };
            let mut more: Vec<View> = Vec::new();
            if !check.help.is_empty() {
                more.push(body(check.help.clone()).into());
            }
            more.push(hint(check.term.clone()).into());
            children.push(
                Expander::new()
                    .horizontal_alignment(HorizontalAlignment::Stretch)
                    .horizontal_content_alignment(HorizontalAlignment::Stretch)
                    .header(
                        Grid::new()
                            .columns([GridLength::Auto, GridLength::STAR, GridLength::Auto])
                            .column_spacing(16.0)
                            .margin(Thickness::new(0.0, 12.0, 0.0, 12.0))
                            .children((
                                glyph(code).foreground(brush).vertical_alignment(VerticalAlignment::Center),
                                Border::new().grid_column(1).content(label(check.name.clone(), check.detail.clone())),
                                hint(check.who.clone()).vertical_alignment(VerticalAlignment::Center).grid_column(2),
                            )),
                    )
                    .content(StackPanel::new().spacing(8.0).children(more))
                    .into(),
            );
        }
        if !report.hardware.is_empty() {
            children.push(heading(self.t("Hardware_Title")).into());
            children.push(hint(self.t("Hardware_Hint")).margin(Thickness::new(1.0, 0.0, 0.0, 6.0)).into());
            let rows: Vec<View> = report.hardware.iter().map(hardware_row).collect();
            children.push(padded(StackPanel::new().spacing(12.0).children(rows)).into());
        }
        if !passed.is_empty() {
            children.push(heading(self.t("Check_Passed")).into());
            let rows: Vec<View> = passed
                .iter()
                .map(|check| {
                    Grid::new()
                        .columns([GridLength::Auto, GridLength::STAR])
                        .column_spacing(16.0)
                        .children((
                            glyph("\u{E73E}")
                                .foreground(ThemeBrush::AccentText)
                                .vertical_alignment(VerticalAlignment::Center),
                            Border::new().grid_column(1).content(label(check.name.clone(), check.detail.clone())),
                        ))
                        .into()
                })
                .collect();
            children.push(padded(StackPanel::new().spacing(12.0).children(rows)).into());
        }
        children.push(self.check_again(context));
        column(children).into()
    }

    fn distribution(&self, context: &Context) -> View {
        let planned = |name: String, about: String| -> View { row(name, about, hint(self.t("Dist_Planned"))) };
        let mirrors = model::MIRRORS.iter().map(|code| self.t(&format!("Mirror_{code}"))).collect();
        column(vec![
            row(
                "Arch Linux".into(),
                format!("{} {}", self.t("Dist_Arch_Desc"), self.t("Dist_Arch_Image")),
                strong(self.t("Dist_Selected")).foreground(ThemeBrush::AccentText),
            ),
            planned("Debian".into(), self.t("Dist_Debian_Desc")),
            planned(self.t("Dist_More"), self.t("Dist_More_Desc")),
            heading(self.t("Dist_Image")).into(),
            row(
                self.t("Dist_Mirror"),
                self.t("Dist_Mirror_Hint"),
                self.combo(self.t("Dist_Mirror"), mirrors, self.answers.mirror, Message::Mirror, context),
            ),
            padded(label(self.t("Dist_Image_Pending"), self.t("Dist_Image_Hint"))).into(),
        ])
        .into()
    }

    fn account(&self, context: &Context) -> View {
        let columns = if self.width > 620.0 { 2 } else { 1 };
        let fields = tiles(
            vec![
                Border::new().margin(Thickness::new(0.0, 0.0, 12.0, 12.0)).content(
                    TextBox::new()
                        .header(self.t("Setup_UserName"))
                        .text(self.answers.user.clone())
                        .on_text_changed(context.callback(|value: Rc<str>| Message::User(value.to_string()))),
                ),
                Border::new().margin(Thickness::new(0.0, 0.0, 0.0, 12.0)).content(
                    TextBox::new()
                        .header(self.t("Setup_ComputerName"))
                        .text(self.answers.computer.clone())
                        .on_text_changed(context.callback(|value: Rc<str>| Message::Computer(value.to_string()))),
                ),
                Border::new().margin(Thickness::new(0.0, 0.0, 12.0, 0.0)).content(
                    PasswordBox::new()
                        .header(self.t("Setup_Password"))
                        .password(self.answers.password.clone())
                        .on_password_changed(context.callback(|value: Rc<str>| Message::Password(value.to_string()))),
                ),
                Border::new().content(
                    PasswordBox::new()
                        .header(self.t("Setup_Confirm"))
                        .password(self.answers.confirm.clone())
                        .on_password_changed(context.callback(|value: Rc<str>| Message::Confirm(value.to_string()))),
                ),
            ],
            columns,
        );
        let mut children: Vec<View> = vec![padded(fields).into()];

        // Simple mode keeps the region, desktop and device profile at their
        // recommended values and does not ask about them.
        if !self.simple {
            let locales = model::LOCALES.iter().map(|code| self.t(&format!("Lang_{code}"))).collect();
            let keyboards = model::KEYBOARDS.iter().map(|code| self.t(&format!("Kbd_{code}"))).collect();
            let zones = model::ZONES.iter().map(|zone| zone.to_string()).collect();
            let (language, zone, keyboard) =
                (self.t("Setup_Language"), self.t("Setup_TimeZone"), self.t("Setup_Keyboard"));
            children.push(heading(self.t("Row_Region")).into());
            children.push(row(
                language.clone(),
                String::new(),
                self.combo(language, locales, self.answers.locale, Message::Locale, context),
            ));
            children.push(row(
                zone.clone(),
                String::new(),
                self.combo(zone, zones, self.answers.zone, Message::Zone, context),
            ));
            children.push(row(
                keyboard.clone(),
                String::new(),
                self.combo(keyboard, keyboards, self.answers.keyboard, Message::Keyboard, context),
            ));
            children.push(heading(self.t("Setup_Desktop")).into());
            for (index, code) in model::DESKTOPS.iter().enumerate() {
                children.push(
                    self.pick(
                        "desktop",
                        self.t(&format!("Desktop_{code}")),
                        self.t(&format!("Desktop_{code}_Desc")),
                        self.answers.desktop == index,
                        Message::Desktop(index),
                        context,
                    )
                    .into(),
                );
            }
            if let Some(profile) = &self.profile {
                children.push(heading(self.t("Row_Profile")).into());
                children.push(
                    self.tick(
                        self.texts.fill("Setup_Profile", &[profile]),
                        self.t("Setup_Profile_Hint"),
                        self.answers.profile,
                        Message::Profile,
                        context,
                    )
                    .into(),
                );
            }
        }
        column(children).into()
    }

    fn programs_page(&self, context: &Context) -> View {
        let desktop = model::DESKTOPS[self.answers.desktop] != "none";
        let columns = if self.width > 900.0 { 2 } else { 1 };
        let mut children: Vec<View> = Vec::new();
        for group in &self.groups {
            let cards: Vec<Border> = group
                .programs
                .iter()
                .filter(|program| desktop || !program.needs_desktop)
                .map(|program| {
                    let id = program.id.clone();
                    self.tick(
                        program.name.clone(),
                        program.about.clone(),
                        self.answers.programs.contains(&program.id),
                        move |on| Message::Tick(id.clone(), on),
                        context,
                    )
                })
                .collect();
            if cards.is_empty() {
                continue;
            }
            children.push(heading(group.name.clone()).into());
            if !group.about.is_empty() {
                children.push(hint(group.about.clone()).margin(Thickness::new(1.0, -4.0, 0.0, 6.0)).into());
            }
            children.push(tiles(cards, columns));
        }
        if let Some((good, text)) = &self.file_note {
            let severity = if *good { InfoBarSeverity::Success } else { InfoBarSeverity::Error };
            children
                .push(notice(severity, String::new(), text.clone()).margin(Thickness::new(0.0, 16.0, 0.0, 0.0)).into());
        }
        children.push(
            Grid::new()
                .columns([GridLength::STAR, GridLength::Auto])
                .column_spacing(16.0)
                .margin(Thickness::new(1.0, 20.0, 0.0, 0.0))
                .children((
                    hint(self.t("Programs_File_Hint")).vertical_alignment(VerticalAlignment::Center),
                    self.button("Programs_Add", ButtonStyle::Default, true, Message::AddFile, context).grid_column(1),
                ))
                .into(),
        );
        column(children).into()
    }

    fn disk(&self, context: &Context) -> View {
        let Some(report) = &self.report else { return self.check_again(context) };
        let disk = report.disk;
        let linux = self.answers.linux;
        let after = disk.windows - disk.boot - linux;
        let free = gib((disk.free - disk.boot - linux).floor());
        let file_systems = vec!["ext4".to_string(), "Btrfs".to_string()];
        let mut children: Vec<View> = vec![
            heading(self.t("Disk_Now")).into(),
            self.bar(vec![(
                1.0,
                self.texts.fill("Disk_Windows_Now", &[&gib(disk.windows.floor()), &gib(disk.free.floor())]),
                false,
            )]),
            heading(self.t("Disk_After")).into(),
            self.bar(vec![
                (after, self.texts.fill("Disk_Windows_After", &[&gib(after.floor())]), false),
                (linux, self.texts.fill("Disk_Linux", &[&gib(linux)]), true),
            ]),
            heading(self.t("Disk_Space")).into(),
            padded(
                StackPanel::new().spacing(4.0).children((
                    Grid::new().columns([GridLength::STAR, GridLength::Auto]).children((
                        hint(self.texts.fill("Disk_WindowsFree", &[&free]))
                            .vertical_alignment(VerticalAlignment::Center),
                        strong(format!("{} GiB", gib(linux))).font_size(20.0).grid_column(1),
                    )),
                    Slider::new()
                        .minimum(disk.minimum)
                        .maximum(disk.maximum)
                        .step_frequency(disk.step)
                        .value(linux)
                        .automation_name(self.t("Disk_Space"))
                        .on_value_changed(context.callback(Message::Linux)),
                    Grid::new().columns([GridLength::STAR, GridLength::Auto]).children((
                        hint(self.texts.fill("Disk_Min", &[&gib(disk.minimum)])),
                        hint(self.texts.fill("Disk_Max", &[&gib(disk.maximum)])).grid_column(1),
                    )),
                )),
            )
            .into(),
        ];
        if !self.simple {
            children.push(heading(self.t("Disk_FileSystem")).into());
            children.push(row(
                self.t("Disk_FileSystem"),
                self.t("Disk_FileSystem_Hint"),
                self.combo(
                    self.t("Disk_FileSystem"),
                    file_systems,
                    self.answers.file_system,
                    Message::FileSystem,
                    context,
                )
                .width(140.0),
            ));
        }
        column(children).into()
    }

    fn review_page(&self, context: &Context) -> View {
        let Some(review) = &self.review else {
            return ProgressRing::new().is_active(true).is_indeterminate(true).into();
        };
        let choices: Vec<View> = review
            .choices
            .iter()
            .map(|(name, value)| {
                Grid::new()
                    .columns([GridLength::Pixel(140.0), GridLength::STAR])
                    .children((body(name.clone()).opacity(0.72), body(value.clone()).grid_column(1)))
                    .into()
            })
            .collect();
        let changes: Vec<View> = review
            .changes
            .iter()
            .enumerate()
            .map(|(index, change)| {
                Grid::new()
                    .columns([GridLength::Pixel(28.0), GridLength::STAR])
                    .children((body(format!("{}.", index + 1)).opacity(0.72), body(change.clone()).grid_column(1)))
                    .into()
            })
            .collect();
        let network: View = match &self.wifi {
            Some(name) => self
                .tick(
                    self.texts.fill("Review_Wifi_Check", &[name]),
                    self.t("Review_Wifi_Hint"),
                    self.answers.wifi,
                    Message::Wifi,
                    context,
                )
                .into(),
            None => notice(InfoBarSeverity::Warning, String::new(), self.t("Review_Wifi_None")).into(),
        };
        column(vec![
            heading(self.t("Review_Choices")).into(),
            padded(StackPanel::new().spacing(8.0).children(choices)).into(),
            heading(self.t("Review_Changes")).into(),
            padded(StackPanel::new().spacing(8.0).children(changes)).into(),
            notice(InfoBarSeverity::Informational, String::new(), self.t("Review_Notice")).into(),
            heading("Wi-Fi".into()).into(),
            network,
            heading(self.t("Review_Boot_Title")).into(),
            padded(body(self.t("Review_Boot_Text"))).into(),
            heading(self.t("Step_Review")).into(),
            self.tick(self.t("Review_Backup"), String::new(), self.backup, Message::Backup, context).into(),
            self.button("Review_SavePlan", ButtonStyle::TextLink, true, Message::SavePlan, context)
                .margin(Thickness::new(0.0, 8.0, 0.0, 0.0))
                .into(),
        ])
        .into()
    }

    // ---- the work --------------------------------------------------------

    fn install_page(&self, context: &Context) -> View {
        // With keys, what stays on the page keeps its state while the result
        // appears above it.
        let mut children: Vec<(&str, View)> = Vec::new();
        if self.practice {
            children
                .push(("practice", notice(InfoBarSeverity::Warning, String::new(), self.t("Install_DryRun")).into()));
        }
        if let Some(result) = self.install_result(context) {
            children.push(("result", result));
        }
        let stages: Vec<View> = self.work.stages.iter().map(|stage| self.stage(stage)).collect();
        children.push((
            "stages",
            padded(StackPanel::new().spacing(14.0).children(stages)).margin(Thickness::new(0.0, 8.0, 0.0, 4.0)).into(),
        ));
        if self.work.busy {
            let cancel =
                self.button("Install_Cancel", ButtonStyle::Default, !self.work.cancelling, Message::Cancel, context);
            children.push(("cancel", cancel.into()));
            children.push(("notice", hint(self.t("Install_Notice")).margin(Thickness::new(1.0, 8.0, 0.0, 4.0)).into()));
        }
        children.push(("details", self.details(context)));
        StackPanel::new().spacing(4.0).keyed_children(children.into_iter().map(|(key, view)| keyed(key, view))).into()
    }

    fn stage(&self, stage: &model::Stage) -> View {
        let waiting = matches!(stage.state, StageState::Waiting | StageState::Skipped);
        let mark: View = match stage.state {
            StageState::Running => {
                ProgressRing::new().is_active(true).is_indeterminate(true).width(18.0).height(18.0).into()
            }
            StageState::Done => glyph("\u{E73E}").foreground(ThemeBrush::AccentText).into(),
            StageState::Skipped => glyph("\u{E738}").opacity(0.6).into(),
            StageState::Failed => glyph("\u{EA39}").foreground(ThemeBrush::SystemCritical).into(),
            StageState::Waiting => glyph("\u{ECCA}").opacity(0.4).into(),
        };
        let state = match stage.state {
            StageState::Waiting => "Install_Waiting",
            StageState::Running => "Install_State_Running",
            StageState::Done => "Install_State_Done",
            StageState::Skipped => "Install_State_Skipped",
            StageState::Failed => "Install_State_Failed",
        };
        let mut middle: Vec<View> = vec![body(self.t(stage.text)).opacity(if waiting { 0.72 } else { 1.0 }).into()];
        if let (StageState::Running, Some(fraction)) = (stage.state, stage.fraction) {
            middle.push(ProgressBar::new().minimum(0.0).maximum(1.0).value(fraction).into());
        }
        let right = if stage.state == StageState::Running && !stage.detail.is_empty() {
            stage.detail.clone()
        } else {
            self.t(state)
        };
        Grid::new()
            .columns([GridLength::Pixel(22.0), GridLength::STAR, GridLength::Auto])
            .column_spacing(14.0)
            .children((
                Border::new().vertical_alignment(VerticalAlignment::Center).content(mark),
                StackPanel::new()
                    .spacing(6.0)
                    .vertical_alignment(VerticalAlignment::Center)
                    .grid_column(1)
                    .children(middle),
                hint(right).vertical_alignment(VerticalAlignment::Center).grid_column(2),
            ))
            .into()
    }

    fn install_result(&self, context: &Context) -> Option<View> {
        let (outcome, message) = self.work.result.as_ref()?;
        let real = *outcome == Outcome::Completed && !self.practice;
        let (severity, title, text) = match outcome {
            Outcome::Completed => (
                InfoBarSeverity::Success,
                self.t(if real { "Install_Done_Title" } else { "Install_Done_DryRun_Title" }),
                self.t(if !real {
                    "Install_Done_DryRun_Text"
                } else if self.work.later {
                    "Install_RestartLater_Text"
                } else {
                    "Install_Done_Text"
                }),
            ),
            other => {
                let consequence = self.t(match other {
                    Outcome::Cancelled => "Install_Stopped_Clean",
                    Outcome::RolledBack => "Install_Stopped_RolledBack",
                    _ => "Install_Stopped_Failed",
                });
                let text = if message.is_empty() { consequence } else { format!("{message}\n{consequence}") };
                let severity =
                    if *other == Outcome::Failed { InfoBarSeverity::Error } else { InfoBarSeverity::Warning };
                (severity, self.t("Install_Stopped_Title"), text)
            }
        };
        let mut buttons: Vec<View> = Vec::new();
        if real {
            buttons.push(
                self.button("Install_RestartNow", ButtonStyle::Accent, true, Message::RestartNow, context).into(),
            );
            if !self.work.later {
                buttons.push(
                    self.button("Install_RestartLater", ButtonStyle::Default, true, Message::RestartLater, context)
                        .into(),
                );
            }
        } else if *outcome != Outcome::Completed {
            buttons.push(
                self.button("Install_Retry", ButtonStyle::Accent, self.engine.is_some(), Message::Retry, context)
                    .into(),
            );
        }
        buttons.push(self.button("Install_OpenLog", ButtonStyle::Default, true, Message::OpenLogs, context).into());
        Some(
            column(vec![
                notice(severity, title, text).into(),
                StackPanel::new()
                    .orientation(Orientation::Horizontal)
                    .spacing(8.0)
                    .margin(Thickness::new(0.0, 8.0, 0.0, 4.0))
                    .children(buttons)
                    .into(),
            ])
            .into(),
        )
    }

    /// The technical log: what was done, or in a practice run what would be.
    fn details(&self, context: &Context) -> View {
        let log = if self.work.details { self.work.log.clone() } else { String::new() };
        Expander::new()
            .horizontal_alignment(HorizontalAlignment::Stretch)
            .horizontal_content_alignment(HorizontalAlignment::Stretch)
            .is_expanded(self.work.details)
            .on_is_expanded_changed(context.callback(Message::Details))
            .header(self.t("Install_Details"))
            .content(
                TextBlock::new()
                    .text(log)
                    .font_family("Consolas")
                    .font_size(12.0)
                    .is_text_selection_enabled(true)
                    .text_wrapping(TextWrapping::Wrap),
            )
            .into()
    }

    fn manage(&self, context: &Context) -> View {
        let mut children: Vec<View> = Vec::new();
        if self.practice {
            children.push(notice(InfoBarSeverity::Warning, String::new(), self.t("Manage_DryRun")).into());
        }
        if let Some(pending) = &self.pending {
            children.push(padded(body(pending.status.clone())).into());
            children.push(heading(self.t("Manage_Changes")).into());
            let changes: Vec<View> =
                pending.changes.iter().map(|change| body(format!("\u{2022}  {change}")).into()).collect();
            children.push(padded(StackPanel::new().spacing(8.0).children(changes)).into());
        }

        let undone = matches!(self.work.result, Some((Outcome::RolledBack, _)));
        let mut buttons: Vec<View> = Vec::new();
        if let Some((outcome, message)) = &self.work.result {
            let (severity, key) = match outcome {
                Outcome::RolledBack if self.practice => (InfoBarSeverity::Success, "Manage_Done_DryRun"),
                Outcome::RolledBack => (InfoBarSeverity::Success, "Manage_Done"),
                // What comes back when the removal never began, as when the
                // administrator prompt is answered with No.
                Outcome::Cancelled => (InfoBarSeverity::Warning, "Manage_NotStarted"),
                _ => (InfoBarSeverity::Error, "Manage_Failed"),
            };
            let detail = if undone { String::new() } else { message.clone() };
            children.push(notice(severity, self.t(key), detail).margin(Thickness::new(0.0, 12.0, 0.0, 0.0)).into());
        }
        if undone {
            buttons.push(self.button("Manage_Continue", ButtonStyle::Accent, true, Message::Continue, context).into());
        } else if self.work.busy {
            children.push(body(self.t("Manage_Working")).margin(Thickness::new(1.0, 16.0, 0.0, 6.0)).into());
            children.push(ProgressBar::new().is_indeterminate(true).into());
        } else {
            children.push(
                self.tick(self.t("Manage_Confirm"), String::new(), self.confirm, Message::RemoveConfirmed, context)
                    .margin(Thickness::new(0.0, 16.0, 0.0, 0.0))
                    .into(),
            );
            buttons.push(self.button("Manage_Remove", ButtonStyle::Accent, true, Message::Remove, context).into());
        }
        if !self.work.log.is_empty() {
            children
                .push(Border::new().margin(Thickness::new(0.0, 12.0, 0.0, 0.0)).content(self.details(context)).into());
        }
        Grid::new()
            .rows([GridLength::STAR, GridLength::Auto])
            .children((
                page(
                    "manage".into(),
                    self.t("Manage_Title"),
                    self.t("Manage_Subtitle"),
                    false,
                    self.width,
                    column(children).into(),
                ),
                self.footer(buttons),
            ))
            .into()
    }
}

/// What to expect from one part: never in colour alone, always in words too.
fn hardware_row(part: &model::Part) -> View {
    let (code, brush) = match part.status.as_str() {
        "confirmed" | "works" => ("\u{E73E}", ThemeBrush::AccentText),
        "no" => ("\u{E711}", ThemeBrush::SystemCritical),
        _ => ("\u{E9CE}", ThemeBrush::PrimaryText),
    };
    let about = [&part.name, &part.note].into_iter().filter(|text| !text.is_empty()).cloned().collect::<Vec<_>>();
    Grid::new()
        .columns([GridLength::Auto, GridLength::STAR, GridLength::Auto])
        .column_spacing(16.0)
        .children((
            glyph(code).foreground(brush).vertical_alignment(VerticalAlignment::Center),
            Border::new().grid_column(1).content(label(part.kind.clone(), about.join("\n"))),
            hint(part.text.clone()).vertical_alignment(VerticalAlignment::Center).grid_column(2),
        ))
        .into()
}
