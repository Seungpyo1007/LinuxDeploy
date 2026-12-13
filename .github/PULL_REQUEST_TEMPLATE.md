## What and why

<!-- What does this change, and what problem does it solve? Link the issue: Closes #123 -->

## How it was tested

<!-- Build configuration, PC or virtual machine, what you clicked through. -->

## Checklist

- [ ] The branch starts from `develop` (or `main` for a hotfix) and targets it
- [ ] Commits follow Conventional Commits
- [ ] `msbuild LinuxDeploy.sln /p:Configuration=Release /p:Platform=x64` passes without warnings
- [ ] New interface texts exist in `en.txt`, `ko.txt` and `ja.txt`
- [ ] `CHANGELOG.md` has a line under "Unreleased" if a user can notice the change
- [ ] Anything that writes to a disk, partition table or UEFI variable supports dry-run mode and was run in a virtual machine
