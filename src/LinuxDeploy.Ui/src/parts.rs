//! Pieces the pages are made of, in the proportions of Windows Settings.

use windows_reactor::*;

/// Width of the text and cards of a page.
pub const PAGE_WIDTH: f64 = 900.0;

pub fn card(content: impl Into<View>) -> Border {
    Border::new()
        .background(ThemeBrush::CardBackground)
        .border_brush(ThemeBrush::CardStroke)
        .border_thickness(1.0)
        .corner_radius(CornerRadius::uniform(6.0))
        .content(content)
}

/// A card with the usual room around its content.
pub fn padded(content: impl Into<View>) -> Border {
    card(content).padding(16.0)
}

pub fn heading(text: String) -> TextBlock {
    TextBlock::new()
        .text(text)
        .font_weight(FontWeight::SEMI_BOLD)
        .automation_heading_level(AutomationHeadingLevel::Level2)
        .margin(Thickness::new(1.0, 20.0, 0.0, 6.0))
}

pub fn body(text: String) -> TextBlock {
    TextBlock::new().text(text).text_wrapping(TextWrapping::Wrap)
}

pub fn strong(text: String) -> TextBlock {
    body(text).font_weight(FontWeight::SEMI_BOLD)
}

/// Smaller, quieter text.
pub fn hint(text: String) -> TextBlock {
    body(text).font_size(12.0).opacity(0.72)
}

/// A name with an explanation below it.
pub fn label(name: String, about: String) -> View {
    if about.is_empty() {
        return body(name).into();
    }
    StackPanel::new().spacing(2.0).children((body(name), hint(about))).into()
}

/// A settings row: text on the left, a control on the right.
pub fn row(name: String, about: String, control: impl Into<View>) -> View {
    padded(Grid::new().columns([GridLength::STAR, GridLength::Auto]).column_spacing(24.0).children((
        Border::new().vertical_alignment(VerticalAlignment::Center).content(label(name, about)),
        Border::new().vertical_alignment(VerticalAlignment::Center).grid_column(1).content(control),
    )))
    .into()
}

pub fn notice(severity: InfoBarSeverity, title: String, message: String) -> InfoBar {
    InfoBar::new().severity(severity).title(title).message(message).is_closable(false).is_open(true)
}

pub fn column(children: Vec<View>) -> StackPanel {
    StackPanel::new().spacing(4.0).children(children)
}

/// Cards side by side, or below each other in a narrow window.
pub fn tiles(cards: Vec<Border>, columns: usize) -> View {
    let rows = cards.len().div_ceil(columns);
    let cards: Vec<View> = cards
        .into_iter()
        .enumerate()
        .map(|(index, card)| card.grid_row((index / columns) as i32).grid_column((index % columns) as i32).into())
        .collect();
    Grid::new()
        .columns(vec![GridLength::STAR; columns])
        .rows(vec![GridLength::Auto; rows])
        .column_spacing(4.0)
        .row_spacing(4.0)
        .children(cards)
        .into()
}

/// A page: title, a line about it, and its content. A new key makes a new
/// page, and WinUI plays its own entrance for it.
///
/// `room` is the width there is. The width is set and not left to WinUI,
/// which places content narrower than its limit off the middle.
pub fn page(key: String, title: String, subtitle: String, centered: bool, room: f64, content: View) -> View {
    let side = if centered { HorizontalAlignment::Center } else { HorizontalAlignment::Left };
    let align = if centered { TextAlignment::Center } else { TextAlignment::Left };
    let scroll = ScrollViewer::new().content(
        StackPanel::new()
            .width((room - 72.0).clamp(240.0, if centered { 680.0 } else { PAGE_WIDTH }))
            .horizontal_alignment(HorizontalAlignment::Center)
            .margin(Thickness::new(36.0, if centered { 40.0 } else { 22.0 }, 36.0, 32.0))
            .children((
                TextBlock::new()
                    .text(title)
                    .font_size(if centered { 34.0 } else { 28.0 })
                    .font_weight(FontWeight::SEMI_BOLD)
                    .automation_heading_level(AutomationHeadingLevel::Level1)
                    .horizontal_alignment(side)
                    .text_alignment(align)
                    .text_wrapping(TextWrapping::Wrap),
                body(subtitle).opacity(0.72).horizontal_alignment(side).text_alignment(align).margin(Thickness::new(
                    0.0,
                    4.0,
                    0.0,
                    if centered { 28.0 } else { 8.0 },
                )),
                content,
            )),
    );
    Grid::new().children_transitions([ThemeTransition::Entrance]).keyed_children([keyed(key, scroll)]).into()
}
