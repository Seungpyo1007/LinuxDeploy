// menu.conf and menu.bin, the two files next to the program.
#pragma once

#include "canvas.h"
#include "efi.h"

struct Settings {
    int timeout = 5;                     // seconds; 0 waits for a choice
    bool hasWindows = false;
    efi::Guid windows{};                 // partition Windows starts from
    const wchar_t* linuxPath = nullptr;  // the kernel
    wchar_t* linuxOptions = nullptr;
    const wchar_t* fallback = nullptr;   // the boot loader used when anything goes wrong
};

// Written by the installer as "name=value" lines.
bool ReadSettings(Settings& settings);

// The numbers are shared with BootMenuArt.cs, which writes the file.
enum class PictureId : std::uint32_t {
    LinuxIcon = 1, WindowsIcon, LinuxName, WindowsName, Ring, ButtonRing, ShutDown, Restart, Cursor,
    Countdown = 100,  // 101 is one second left, 102 is two seconds and so on
};

constexpr int MaxCountdown = 9;

struct Pictures {
    Picture linuxIcon, windowsIcon, linuxName, windowsName, ring, buttonRing, shutDown, restart, cursor;
    Picture countdown[MaxCountdown + 1];
};

// Reads the pictures LinuxDeploy drew on Windows and resizes them. They are
// stored several times larger than a small screen needs.
bool ReadPictures(Pictures& pictures, float scale);
