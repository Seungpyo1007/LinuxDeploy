#include "settings.h"

#include "firmware.h"

namespace {

constexpr const wchar_t* SettingsPath = L"\\EFI\\LinuxDeploy\\menu.conf";
constexpr const wchar_t* PicturesPath = L"\\EFI\\LinuxDeploy\\menu.bin";

// The value when the line starts with the name, otherwise nullptr.
const char* Value(const char* line, const char* name) {
    while (*name != 0) {
        if (*line++ != *name++) return nullptr;
    }
    return *line == '=' ? line + 1 : nullptr;
}

wchar_t* Widen(const char* text) {
    std::size_t length = 0;
    while (text[length] != 0) length++;
    auto wide = static_cast<wchar_t*>(firmware::Allocate((length + 1) * sizeof(wchar_t)));
    for (std::size_t i = 0; wide != nullptr && i < length; i++) wide[i] = static_cast<unsigned char>(text[i]);
    return wide;
}

bool ParseGuid(const char* text, efi::Guid& guid) {
    // Where each written byte lies in memory.
    static constexpr int Order[16] = {3, 2, 1, 0, 5, 4, 7, 6, 8, 9, 10, 11, 12, 13, 14, 15};
    auto bytes = reinterpret_cast<std::uint8_t*>(&guid);
    int digits = 0;
    for (; *text != 0; text++) {
        if (*text == '-') continue;
        int value;
        if (*text >= '0' && *text <= '9') value = *text - '0';
        else if (*text >= 'a' && *text <= 'f') value = *text - 'a' + 10;
        else if (*text >= 'A' && *text <= 'F') value = *text - 'A' + 10;
        else return false;
        if (digits == 32) return false;
        std::uint8_t& byte = bytes[Order[digits / 2]];
        byte = static_cast<std::uint8_t>((byte << 4) | value);
        digits++;
    }
    return digits == 32;
}

std::uint32_t Read32(const std::uint8_t* at) { return *reinterpret_cast<const __unaligned std::uint32_t*>(at); }

// Resizes by averaging every stored dot that falls into a screen dot.
Picture Resize(const std::uint8_t* data, int width, int height, int bytesPerDot, std::uint32_t color, float ratio) {
    Picture result;
    int targetWidth = static_cast<int>(width * ratio + 0.5f);
    int targetHeight = static_cast<int>(height * ratio + 0.5f);
    if (targetWidth < 1) targetWidth = 1;
    if (targetHeight < 1) targetHeight = 1;
    result.pixels = static_cast<std::uint32_t*>(
        firmware::Allocate(static_cast<std::size_t>(targetWidth) * targetHeight * 4));
    if (result.pixels == nullptr) return result;
    result.width = targetWidth;
    result.height = targetHeight;

    float stepX = static_cast<float>(width) / targetWidth;
    float stepY = static_cast<float>(height) / targetHeight;
    for (int y = 0; y < targetHeight; y++) {
        float top = y * stepY, bottom = top + stepY;
        for (int x = 0; x < targetWidth; x++) {
            float left = x * stepX, right = left + stepX;
            float sum[4] = {};
            float total = 0;
            for (int row = static_cast<int>(top); row < height && row < bottom; row++) {
                float rowEnd = row + 1.0f < bottom ? row + 1.0f : bottom;
                float rowStart = row > top ? static_cast<float>(row) : top;
                for (int column = static_cast<int>(left); column < width && column < right; column++) {
                    float columnEnd = column + 1.0f < right ? column + 1.0f : right;
                    float columnStart = column > left ? static_cast<float>(column) : left;
                    float weight = (rowEnd - rowStart) * (columnEnd - columnStart);
                    if (weight <= 0) continue;
                    const std::uint8_t* dot = data + (static_cast<std::size_t>(row) * width + column) * bytesPerDot;
                    total += weight;
                    for (int channel = 0; channel < bytesPerDot; channel++) sum[channel] += weight * dot[channel];
                }
            }
            if (total <= 0) continue;
            std::uint32_t pixel = 0;
            if (bytesPerDot == 4) {
                for (int channel = 0; channel < 4; channel++) {
                    pixel |= static_cast<std::uint32_t>(sum[channel] / total + 0.5f) << (channel * 8);
                }
            } else {
                float cover = sum[0] / total;
                for (int channel = 0; channel < 3; channel++) {
                    auto level = static_cast<float>((color >> (channel * 8)) & 0xFF);
                    pixel |= static_cast<std::uint32_t>(level * cover / 255.0f + 0.5f) << (channel * 8);
                }
                pixel |= static_cast<std::uint32_t>(cover + 0.5f) << 24;
            }
            result.pixels[static_cast<std::size_t>(y) * targetWidth + x] = pixel;
        }
    }
    return result;
}

Picture* Slot(Pictures& pictures, std::uint32_t id) {
    switch (static_cast<PictureId>(id)) {
        case PictureId::LinuxIcon: return &pictures.linuxIcon;
        case PictureId::WindowsIcon: return &pictures.windowsIcon;
        case PictureId::LinuxName: return &pictures.linuxName;
        case PictureId::WindowsName: return &pictures.windowsName;
        case PictureId::Ring: return &pictures.ring;
        case PictureId::ButtonRing: return &pictures.buttonRing;
        case PictureId::ShutDown: return &pictures.shutDown;
        case PictureId::Restart: return &pictures.restart;
        case PictureId::Cursor: return &pictures.cursor;
        default: break;
    }
    auto first = static_cast<std::uint32_t>(PictureId::Countdown);
    return id > first && id <= first + MaxCountdown ? &pictures.countdown[id - first] : nullptr;
}

}  // namespace

bool ReadSettings(Settings& settings) {
    firmware::Data data = firmware::ReadFile(SettingsPath);
    if (data.bytes == nullptr) return false;
    auto text = reinterpret_cast<char*>(data.bytes);
    for (char* line = text; line < text + data.size;) {
        char* end = line;
        while (*end != 0 && *end != '\n') end++;
        char* next = end + 1;
        *end = 0;
        if (end > line && end[-1] == '\r') end[-1] = 0;

        if (const char* timeout = Value(line, "timeout")) {
            int seconds = 0;
            for (; *timeout >= '0' && *timeout <= '9' && seconds <= MaxCountdown; timeout++) {
                seconds = seconds * 10 + *timeout - '0';
            }
            settings.timeout = seconds > MaxCountdown ? MaxCountdown : seconds;
        } else if (const char* windows = Value(line, "windows")) {
            settings.hasWindows = ParseGuid(windows, settings.windows);
        } else if (const char* kernel = Value(line, "linux")) {
            settings.linuxPath = Widen(kernel);
        } else if (const char* options = Value(line, "options")) {
            settings.linuxOptions = Widen(options);
        } else if (const char* fallback = Value(line, "fallback")) {
            settings.fallback = Widen(fallback);
        }
        line = next;
    }
    return settings.linuxPath != nullptr && settings.linuxOptions != nullptr;
}

bool ReadPictures(Pictures& pictures, float scale) {
    static constexpr char Magic[] = "LDMENU1";  // with its final zero
    firmware::Data data = firmware::ReadFile(PicturesPath);
    if (data.size < 16) return false;
    for (std::size_t i = 0; i < sizeof(Magic); i++) {
        if (data.bytes[i] != static_cast<std::uint8_t>(Magic[i])) return false;
    }

    std::uint32_t stored = Read32(data.bytes + 8);
    std::uint32_t count = Read32(data.bytes + 12);
    if (stored == 0 || count > 64) return false;
    std::size_t at = 16;
    for (std::uint32_t i = 0; i < count; i++) {
        if (data.size - at < 20) return false;
        const std::uint8_t* header = data.bytes + at;
        std::uint32_t width = Read32(header + 4), height = Read32(header + 8), bytesPerDot = Read32(header + 12);
        at += 20;
        if (width == 0 || height == 0 || width > 8192 || height > 8192 || (bytesPerDot != 1 && bytesPerDot != 4)) {
            return false;
        }
        std::size_t size = static_cast<std::size_t>(width) * height * bytesPerDot;
        if (data.size - at < size) return false;
        Picture* slot = Slot(pictures, Read32(header));
        if (slot != nullptr) {
            *slot = Resize(data.bytes + at, static_cast<int>(width), static_cast<int>(height),
                static_cast<int>(bytesPerDot), Read32(header + 16), scale / static_cast<float>(stored));
        }
        at += size;
    }
    return pictures.linuxIcon.pixels != nullptr && pictures.windowsIcon.pixels != nullptr &&
           pictures.linuxName.pixels != nullptr && pictures.windowsName.pixels != nullptr &&
           pictures.ring.pixels != nullptr;
}
