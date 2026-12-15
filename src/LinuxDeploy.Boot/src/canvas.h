// Draws into memory and copies finished parts to the screen, so nobody sees
// a picture being put together. The screen mode the firmware chose is kept:
// changing it would blank the screen.
#pragma once

#include "efi.h"
#include "firmware.h"

struct Picture {
    int width = 0;
    int height = 0;
    std::uint32_t* pixels = nullptr;  // premultiplied, blue in the lowest byte
};

class Canvas {
public:
    bool Open();

    int Width() const { return width_; }
    int Height() const { return height_; }

    void Clear(const firmware::Area& area);

    // Draws a picture with its left upper corner at x, y, resized by scale.
    void Draw(const Picture& picture, float x, float y, float scale, float opacity);

    void Show(const firmware::Area& area);

    // Takes what the firmware left on the screen to black.
    void FadeOutFirmwareScreen(double milliseconds);

private:
    firmware::Area Clip(const firmware::Area& area) const;
    bool Capture(const firmware::Area& area, double budget);

    efi::Graphics* graphics_ = nullptr;
    int width_ = 0;
    int height_ = 0;
    std::uint32_t* pixels_ = nullptr;
};
