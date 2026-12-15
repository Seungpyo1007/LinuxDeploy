#include "input.h"

#include "firmware.h"

namespace {

// Calls add with every device of a kind. The console's combined device is
// skipped when the real ones are there, or every press would count twice.
template <typename Device, typename Add>
void ForEach(const efi::Guid& guid, Add add) {
    std::size_t count = 0;
    efi::Handle* handles = nullptr;
    if (efi::Failed(firmware::Boot->locateHandleBuffer(2, &guid, nullptr, &count, &handles))) return;
    for (std::size_t i = 0; i < count; i++) {
        void* device = nullptr;
        void* path = nullptr;
        if (efi::Failed(firmware::Boot->handleProtocol(handles[i], &guid, &device)) || device == nullptr) continue;
        bool real = !efi::Failed(firmware::Boot->handleProtocol(handles[i], &efi::DevicePathGuid, &path));
        if (count > 1 && !real) continue;
        add(static_cast<Device*>(device));
    }
}

}  // namespace

void Input::Open(int screenWidth, int screenHeight, float scale) {
    width_ = screenWidth;
    height_ = screenHeight;
    speed_ = scale;
    x_ = screenWidth / 2.0f;
    y_ = screenHeight / 2.0f;
    ForEach<efi::Pointer>(efi::PointerGuid, [&](efi::Pointer* device) {
        if (miceCount_ < MaxDevices) mice_[miceCount_++] = {device, false};
    });
    ForEach<efi::AbsolutePointer>(efi::AbsolutePointerGuid, [&](efi::AbsolutePointer* device) {
        if (touchCount_ < MaxDevices) touches_[touchCount_++] = {device, false};
    });
}

Key Input::ReadKey() {
    efi::TextInput* console = firmware::System->consoleIn;
    efi::InputKey key{};
    if (console == nullptr || efi::Failed(console->readKey(console, &key))) return Key::None;
    switch (key.scanCode) {
        case 0x01: return Key::Up;
        case 0x02: return Key::Down;
        case 0x03: return Key::Right;
        case 0x04: return Key::Left;
        case 0x17: return Key::Fallback;
        default: break;
    }
    if (key.character == L'\r' || key.character == L' ') return Key::Choose;
    return Key::Other;
}

PointerEvent Input::ReadPointer() {
    PointerEvent result;
    for (std::size_t i = 0; i < miceCount_; i++) {
        efi::PointerState state{};
        if (efi::Failed(mice_[i].device->getState(mice_[i].device, &state))) continue;
        if (state.x != 0 || state.y != 0) {
            // Movement is counted per millimetre; eight dots for each.
            const efi::PointerMode* mode = mice_[i].device->mode;
            float perX = mode != nullptr && mode->resolutionX > 0 ? 8.0f / mode->resolutionX : 1.0f;
            float perY = mode != nullptr && mode->resolutionY > 0 ? 8.0f / mode->resolutionY : 1.0f;
            x_ += state.x * perX * speed_;
            y_ += state.y * perY * speed_;
            result.moved = true;
        }
        if (state.left && !mice_[i].down) result.pressed = true;
        mice_[i].down = state.left;
    }

    for (std::size_t i = 0; i < touchCount_; i++) {
        efi::AbsolutePointerState state{};
        const efi::AbsolutePointerMode* mode = touches_[i].device->mode;
        if (mode == nullptr || mode->maxX <= mode->minX || mode->maxY <= mode->minY ||
            efi::Failed(touches_[i].device->getState(touches_[i].device, &state))) {
            continue;
        }
        bool down = (state.buttons & 1) != 0;
        if (state.x >= mode->minX && state.y >= mode->minY) {
            x_ = static_cast<float>(state.x - mode->minX) * width_ / (mode->maxX - mode->minX);
            y_ = static_cast<float>(state.y - mode->minY) * height_ / (mode->maxY - mode->minY);
        }
        if (down && !touches_[i].down) result.pressed = true;
        else if (!down && !touches_[i].down) result.moved = true;
        touches_[i].down = down;
    }

    if (x_ < 0) x_ = 0;
    if (y_ < 0) y_ = 0;
    if (x_ > width_ - 1) x_ = width_ - 1.0f;
    if (y_ > height_ - 1) y_ = height_ - 1.0f;
    return result;
}
