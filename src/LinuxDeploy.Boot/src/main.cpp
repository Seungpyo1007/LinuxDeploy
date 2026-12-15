// LinuxDeploy boot menu: a UEFI program the firmware starts from the Linux
// boot partition. It shows a menu and hands over to the Linux kernel or to
// the Windows boot manager. It reads files from its own partition and writes
// nothing anywhere. Whenever something is missing or fails it starts the
// ordinary boot loader, and without one it returns to the firmware, which
// goes on with its next entry.
#include "canvas.h"
#include "firmware.h"
#include "input.h"
#include "menu.h"
#include "settings.h"

namespace {

constexpr const wchar_t* WindowsLoader = L"\\EFI\\Microsoft\\Boot\\bootmgfw.efi";
constexpr const wchar_t* DefaultFallback = L"\\EFI\\Arch\\grubx64.efi";

// Kept off the stack, of which the firmware gives little.
Pictures MenuPictures;
Canvas MenuCanvas;
Input MenuInput;

efi::Status Run() {
    Settings settings;
    bool ready = ReadSettings(settings);
    if (settings.fallback == nullptr && firmware::FileExists(DefaultFallback)) settings.fallback = DefaultFallback;
    auto fallBack = [&] {
        return settings.fallback == nullptr ? efi::NotFound : firmware::Start(settings.fallback, nullptr, nullptr);
    };

    if (!ready || !MenuCanvas.Open()) return fallBack();
    float scaleX = MenuCanvas.Width() / 1280.0f, scaleY = MenuCanvas.Height() / 800.0f;
    float scale = scaleX < scaleY ? scaleX : scaleY;
    if (!ReadPictures(MenuPictures, scale)) return fallBack();

    MenuCanvas.FadeOutFirmwareScreen(300);
    MenuInput.Open(MenuCanvas.Width(), MenuCanvas.Height(), scale);

    Menu menu(settings, MenuPictures, MenuCanvas, MenuInput, scale);
    switch (menu.Run()) {
        case Choice::Linux:
            firmware::Start(settings.linuxPath, nullptr, settings.linuxOptions);
            break;
        case Choice::Windows:
            firmware::Start(WindowsLoader, &settings.windows, nullptr);
            break;
        case Choice::ShutDown:
            firmware::ShutDown();
        case Choice::Restart:
            firmware::Restart();
        case Choice::Fallback:
            break;
    }
    return fallBack();
}

}  // namespace

extern "C" efi::Status EfiMain(efi::Handle image, efi::SystemTable* system) {
    firmware::Initialize(image, system);
    // The firmware restarts the computer when a program takes five minutes;
    // someone may well leave the menu open for longer.
    firmware::Boot->setWatchdogTimer(0, 0, 0, nullptr);
    return Run();
}
