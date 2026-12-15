//! The texts of the window. The files are the engine's, so both speak with
//! one voice.

use std::collections::HashMap;

const FILES: [(&str, &str); 3] = [
    ("en", include_str!("../../LinuxDeploy.Engine/Localization/Strings/en.txt")),
    ("ko", include_str!("../../LinuxDeploy.Engine/Localization/Strings/ko.txt")),
    ("ja", include_str!("../../LinuxDeploy.Engine/Localization/Strings/ja.txt")),
];

/// Codes of the languages with their own names, in the order they are offered.
pub const LANGUAGES: [(&str, &str); 3] = [("en", "English"), ("ko", "한국어"), ("ja", "日本語")];

type Strings = HashMap<&'static str, String>;

pub struct Texts {
    language: usize,
    strings: [Strings; 3],
}

impl Texts {
    pub fn new() -> Self {
        Self { language: 0, strings: FILES.map(|(_, file)| parse(file)) }
    }

    pub fn set_language(&mut self, code: &str) {
        self.language = LANGUAGES.iter().position(|(own, _)| *own == code).unwrap_or(0);
    }

    pub fn language(&self) -> usize {
        self.language
    }

    /// The text for a key, in English when it is missing, or the key itself.
    pub fn get(&self, key: &str) -> String {
        self.strings[self.language]
            .get(key)
            .or_else(|| self.strings[0].get(key))
            .cloned()
            .unwrap_or_else(|| key.to_string())
    }

    /// The text with {0}, {1} and so on filled in.
    pub fn fill(&self, key: &str, values: &[&str]) -> String {
        let mut text = self.get(key);
        for (index, value) in values.iter().enumerate() {
            text = text.replace(&format!("{{{index}}}"), value);
        }
        text
    }
}

// "key = text" lines; "#" starts a comment and "\n" stands for a line break.
fn parse(file: &'static str) -> Strings {
    file.trim_start_matches('\u{feff}')
        .lines()
        .filter(|line| !line.trim_start().starts_with('#'))
        .filter_map(|line| line.split_once('='))
        .map(|(key, text)| (key.trim(), text.trim().replace("\\n", "\n")))
        .collect()
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn every_language_has_every_text() {
        let [english, korean, japanese] = Texts::new().strings;
        for key in english.keys() {
            assert!(korean.contains_key(key), "ko: {key}");
            assert!(japanese.contains_key(key), "ja: {key}");
        }
    }

    #[test]
    fn values_are_filled_in() {
        let mut texts = Texts::new();
        texts.set_language("en");
        assert!(texts.fill("Disk_Min", &["30"]).contains("30"));
        assert!(!texts.fill("Disk_Min", &["30"]).contains('{'));
        assert_eq!(texts.get("No_Such_Key"), "No_Such_Key");
    }
}
