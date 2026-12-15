// Keyboard, mouse and touch, whichever of them the firmware has drivers for.
#pragma once

#include "efi.h"

enum class Key { None, Left, Right, Up, Down, Choose, Fallback, Other };

struct PointerEvent {
    bool moved = false;    // without a button held, so a cursor is wanted
    bool pressed = false;  // a button or finger went down
};

class Input {
public:
    void Open(int screenWidth, int screenHeight, float scale);

    Key ReadKey();
    PointerEvent ReadPointer();

    int X() const { return static_cast<int>(x_); }
    int Y() const { return static_cast<int>(y_); }

private:
    static constexpr std::size_t MaxDevices = 8;

    struct Mouse {
        efi::Pointer* device;
        bool down;
    };
    struct Touch {
        efi::AbsolutePointer* device;
        bool down;
    };

    Mouse mice_[MaxDevices] = {};
    Touch touches_[MaxDevices] = {};
    std::size_t miceCount_ = 0;
    std::size_t touchCount_ = 0;
    int width_ = 0;
    int height_ = 0;
    float speed_ = 1;
    float x_ = 0;
    float y_ = 0;
};
