//! Talks to LinuxDeploy.Engine.exe, which does the work. Every message is one
//! line of JSON on the engine's standard input or output; see Session.cs.

use serde_json::{Value, json};
use std::io::{BufRead, BufReader, Write};
use std::os::windows::process::CommandExt;
use std::process::{Child, ChildStdin, Command, Stdio};
use std::sync::mpsc::{Receiver, channel};
use std::sync::{Arc, Mutex};

const CREATE_NO_WINDOW: u32 = 0x0800_0000;

/// What came from the engine.
#[derive(Clone)]
pub enum Reply {
    /// The answer to a request: its number, and the result or a text for the user.
    Answer(u64, Result<Value, String>),
    Event(Value),
    /// The engine has ended.
    Gone,
}

/// Where replies arrive. Shared with the background job that waits for them.
#[derive(Clone)]
pub struct Inbox(Arc<Mutex<Receiver<Reply>>>);

impl Inbox {
    /// Waits for the next reply and takes along everything else that is there.
    pub fn wait(&self) -> Vec<Reply> {
        let Ok(inbox) = self.0.lock() else { return vec![Reply::Gone] };
        match inbox.recv() {
            Ok(first) => std::iter::once(first).chain(inbox.try_iter()).collect(),
            Err(_) => vec![Reply::Gone],
        }
    }
}

pub struct Engine {
    process: Child,
    input: ChildStdin,
    last: u64,
}

impl Engine {
    /// Starts the engine next to this program. The options of this program,
    /// such as --dry-run, are the engine's to judge.
    pub fn start() -> std::io::Result<(Self, Inbox)> {
        let program = std::env::current_exe()?.with_file_name("LinuxDeploy.Engine.exe");
        let mut process = Command::new(program)
            .arg("--serve")
            .args(std::env::args().skip(1))
            .stdin(Stdio::piped())
            .stdout(Stdio::piped())
            .creation_flags(CREATE_NO_WINDOW)
            .spawn()?;
        let input = process.stdin.take().expect("the input is a pipe");
        let output = process.stdout.take().expect("the output is a pipe");

        let (sender, receiver) = channel();
        std::thread::spawn(move || {
            for line in BufReader::new(output).lines() {
                let Ok(line) = line else { break };
                if let Some(reply) = read(&line)
                    && sender.send(reply).is_err()
                {
                    return;
                }
            }
            _ = sender.send(Reply::Gone);
        });
        Ok((Self { process, input, last: 0 }, Inbox(Arc::new(Mutex::new(receiver)))))
    }

    pub fn process_id(&self) -> u32 {
        self.process.id()
    }

    /// Sends a request and returns its number. An engine that is gone is told
    /// through the inbox, not here.
    pub fn ask(&mut self, what: &str, mut details: Value) -> u64 {
        self.last += 1;
        if !details.is_object() {
            details = json!({});
        }
        details["id"] = self.last.into();
        details["do"] = what.into();
        _ = writeln!(self.input, "{details}");
        _ = self.input.flush();
        self.last
    }
}

fn read(line: &str) -> Option<Reply> {
    let mut message: Value = serde_json::from_str(line).ok()?;
    if message.get("event").is_some() {
        return Some(Reply::Event(message));
    }
    let id = message.get("id")?.as_u64()?;
    Some(match message.get("error").and_then(Value::as_str) {
        Some(error) => Reply::Answer(id, Err(error.to_string())),
        None => Reply::Answer(id, Ok(message["ok"].take())),
    })
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn messages_are_told_apart() {
        assert!(matches!(read(r#"{"id":3,"ok":{"a":1}}"#), Some(Reply::Answer(3, Ok(value))) if value["a"] == 1));
        assert!(matches!(read(r#"{"id":4,"ok":null}"#), Some(Reply::Answer(4, Ok(Value::Null)))));
        assert!(matches!(read(r#"{"id":5,"error":"no"}"#), Some(Reply::Answer(5, Err(text))) if text == "no"));
        assert!(matches!(read(r#"{"event":"log","line":"x"}"#), Some(Reply::Event(_))));
        assert!(read("not json").is_none());
        assert!(read(r#"{"id":null,"error":"no"}"#).is_none());
    }
}
