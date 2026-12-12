# Contributing

## Commit messages

This project follows [Conventional Commits](https://www.conventionalcommits.org/).

```
<type>(<optional scope>): <summary in imperative mood, no trailing period>

<optional body explaining why, wrapped at 72 columns>
```

Types: `feat`, `fix`, `docs`, `refactor`, `test`, `build`, `ci`, `chore`.

Scopes: `core`, `app`, `providers`, `profiles`, `docs`.

Examples:

```
feat(core): detect BitLocker protection state
fix(app): keep the window responsive during ISO download
```

Keep each commit to one logical change that builds on its own.

## Code

- All code, comments and documentation are written in English.
- C++: C++20, warnings are errors (`/W4 /WX`). Nothing but plain C types
  crosses the `LinuxDeploy.Core` ABI.
- C#: targets .NET Framework 4.8, warnings are errors.
- Formatting follows `.editorconfig`.

## Safety

Any change that writes to a disk, partition table or UEFI variable must
support dry-run mode and be exercised in a virtual machine before it is
merged.
