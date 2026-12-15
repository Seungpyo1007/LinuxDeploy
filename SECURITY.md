# Security policy

LinuxDeploy changes partitions and boot entries, so a mistake can cost
someone their data. Reports about that are taken as seriously as classic
vulnerabilities.

## Supported versions

Only the latest release receives fixes.

## Reporting

Please do not open a public issue for a security problem.

Use **Report a vulnerability** on the
[Security tab](https://github.com/Seungpyo1007/LinuxDeploy/security/advisories/new)
of the repository. The report stays private until a fix is released.

Include:

- the version (`Core version` in the output of
  `LinuxDeploy.Engine.exe --preflight-report report.txt`),
- what happened and what you expected,
- the steps to reproduce it, on a virtual machine if possible.

## What counts

- Data loss, or a PC that no longer starts, caused by LinuxDeploy.
- A downloaded image that is used without its checksum or signature
  being verified.
- Running code or writing files with more rights than the user gave.
- Passwords or encryption passphrases written to disk or to a log in
  clear text.

## What to expect

You get an answer within a week. A confirmed problem is fixed in a patch
release, and the release notes credit you unless you prefer otherwise.
