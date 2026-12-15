# The list of programs

The "Programs" step offers browsers, AI coding tools and code editors. What
it shows comes from a JSON file,
[programs.json](../src/LinuxDeploy.Engine/Programs/programs.json). You can add
to it without building LinuxDeploy:

- put a file named `programs.json` next to `LinuxDeploy.exe`, and it is read
  when the program starts, or
- press "Add a list" on the page and choose a file.

A mistake in the file is shown on the page, and the built-in list stays as
it is.

## An example

This adds a browser and a new group with two programs.

```json
{
  "groups": [
    {
      "id": "browser",
      "programs": [
        {
          "id": "qutebrowser",
          "name": "qutebrowser",
          "about": "Driven from the keyboard, like Vim.",
          "needsDesktop": true,
          "packages": ["qutebrowser"],
          "command": "qutebrowser",
          "desktopFile": "org.qutebrowser.qutebrowser.desktop"
        }
      ]
    },
    {
      "id": "media",
      "name": { "en": "Pictures and video", "ko": "사진과 영상", "ja": "写真と動画" },
      "needsDesktop": true,
      "programs": [
        { "id": "gimp", "name": "GIMP", "packages": ["gimp"] },
        { "id": "vlc", "name": "VLC", "packages": ["vlc"], "selected": true }
      ]
    }
  ]
}
```

## Fields

A group:

| Field | Meaning |
| --- | --- |
| `id` | Lowercase letters, digits and hyphens. `browser`, `ai` and `editor` exist already; using one adds to it |
| `name` | Heading. Needed for a new group |
| `about` | A line below the heading |
| `needsDesktop` | `true` hides the group when Linux is installed without a desktop |
| `programs` | The programs |

A program:

| Field | Meaning |
| --- | --- |
| `id` | As above. An id that exists in the group replaces that program |
| `name`, `about` | What the page shows |
| `packages` | Package names from Arch Linux's own repositories (<https://archlinux.org/packages/>). Packages from the AUR do not work |
| `languagePackages` | More packages for one language: `{ "ko": ["firefox-i18n-ko"] }` |
| `needsDesktop` | `true` hides it when Linux is installed without a desktop |
| `selected` | `true` ticks it from the start |
| `command`, `desktopFile` | Browsers only: the command and the entry in the program menu. The first ticked browser becomes the default |

`name` and `about` are one text for every language, or one for each:
`{ "en": "...", "ko": "...", "ja": "..." }`. A missing language shows the
English text.

`installer` is the address of a maker's own install script, for programs
Arch Linux does not package. It is accepted only in the built-in list,
because it runs whatever that address returns.

## What happens with it

The packages are installed after the system itself. One that does not exist
is left out with a warning in `/var/log/linuxdeploy-install.log`; the
installation goes on.

LinuxDeploy installs AI tools but never handles their accounts. Signing in
happens in each tool, in Linux. For Claude this is also a rule of Anthropic:
other developers' programs may not collect, store or pass on Claude
credentials.
