// What the menu needs from the firmware: memory, time, files and starting
// another boot program.
#pragma once

#include "efi.h"

namespace firmware {

void Initialize(efi::Handle image, efi::SystemTable* system);

extern efi::SystemTable* System;
extern efi::BootServices* Boot;

// Zeroed memory, or nullptr. Nothing is ever given back: the program ends by
// starting an operating system.
void* Allocate(std::size_t size);

// Milliseconds since Initialize.
double Now();

struct Data {
    std::uint8_t* bytes = nullptr;
    std::size_t size = 0;
};

// Reads a whole file from the partition this program was started from. One
// extra zero byte follows the content.
Data ReadFile(const wchar_t* path);

bool FileExists(const wchar_t* path);

// Starts a program on this program's partition or, with an identifier, on
// another one. Returns only when that did not work.
efi::Status Start(const wchar_t* path, const efi::Guid* partition, wchar_t* options);

// The area the firmware drew the manufacturer's logo in, as the firmware
// reports it to operating systems.
struct Area {
    int x = 0, y = 0, width = 0, height = 0;
};
bool LogoArea(Area& area);

[[noreturn]] void ShutDown();
[[noreturn]] void Restart();

}  // namespace firmware
