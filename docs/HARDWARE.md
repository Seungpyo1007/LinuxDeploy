# Hardware

LinuxDeploy reads the ids of the parts in your computer, in Windows and
without changing anything, and says on the "Check" page what to expect from
each in Linux:

| Shown as | Meaning |
| --- | --- |
| Confirmed on this model | Somebody saw it work on this model |
| Should work | Linux lists the part as supported |
| Not known | There is no information. It may work |
| Will not work | Known not to be supported |

The drivers the parts need are named on the review page and installed along
with Linux. They come from Arch Linux's own repositories.

## NVIDIA

Cards from the GTX 16 and RTX 20 series on get the driver from NVIDIA. Older
cards get the open source driver, because NVIDIA's driver for them is no
longer in Arch's repositories. On the first start LinuxDeploy checks whether
the NVIDIA driver took the card. If it did not, the open source driver takes
over before the login screen appears.

## Tell others what works

In Linux, open a terminal:

```bash
linuxdeploy-hardware
```

It lists the parts that have a driver. A driver does not mean that
everything works, so try the parts. Then make a report:

```bash
linuxdeploy-hardware --report
```

Paste it into a
[hardware report](https://github.com/Seungpyo1007/LinuxDeploy/issues/new?template=hardware-report.yml).
It holds the model, the ids of the parts, their drivers and the kernel
version, and no names, serial numbers or network addresses. Nothing is sent
unless you paste it yourself.

## For contributors

- [rules.json](../src/LinuxDeploy.Engine/Hardware/rules.json) says what to
  expect from a part and which packages it needs. The first rule that fits
  counts. `class` is what the part says it is, `listed` names a list in the
  next file.
- [known-ids.txt](../src/LinuxDeploy.Engine/Hardware/known-ids.txt) holds the
  supported ids. `tools/hardware/generate.sh` writes it inside Arch Linux
  from the kernel, libfprint and NVIDIA's own list; do not edit it by hand.
- A part becomes "confirmed" when its id, such as `pci:14C3:7925`, is in
  `confirmed` of the model's file in
  [Profiles](../src/LinuxDeploy.Engine/Profiles). That needs a report in
  which somebody used the part; a driver alone is not enough.

The packages for each graphics card follow
[archinstall](https://github.com/archlinux/archinstall), and the Broadcom
cards that need their own driver come from
[chwd](https://github.com/CachyOS/chwd) of CachyOS, both under the GPL-3.0.
