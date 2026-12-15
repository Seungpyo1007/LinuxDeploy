#include "canvas.h"

namespace {

// Dims a premultiplied pixel; amount runs from 0 to 256.
std::uint32_t Scale(std::uint32_t pixel, std::uint32_t amount) {
    std::uint32_t even = ((pixel & 0x00FF00FF) * amount >> 8) & 0x00FF00FF;
    std::uint32_t odd = ((pixel >> 8) & 0x00FF00FF) * amount & 0xFF00FF00;
    return even | odd;
}

std::uint32_t Over(std::uint32_t top, std::uint32_t bottom) { return top + Scale(bottom, 256 - ((top >> 24) + (top >> 31))); }

std::uint32_t Mix(std::uint32_t a, std::uint32_t b, std::uint32_t amount) { return Scale(a, 256 - amount) + Scale(b, amount); }

int Floor(float value) {
    int whole = static_cast<int>(value);
    return value < static_cast<float>(whole) ? whole - 1 : whole;
}

}  // namespace

bool Canvas::Open() {
    void* found = nullptr;
    efi::Handle console = firmware::System->consoleOutHandle;
    if ((console == nullptr || efi::Failed(firmware::Boot->handleProtocol(console, &efi::GraphicsGuid, &found))) &&
        efi::Failed(firmware::Boot->locateProtocol(&efi::GraphicsGuid, nullptr, &found))) {
        return false;
    }
    graphics_ = static_cast<efi::Graphics*>(found);
    if (graphics_ == nullptr || graphics_->state == nullptr || graphics_->state->info == nullptr) return false;
    width_ = static_cast<int>(graphics_->state->info->width);
    height_ = static_cast<int>(graphics_->state->info->height);
    if (width_ < 640 || height_ < 400 || width_ > 16384 || height_ > 16384) return false;
    pixels_ = static_cast<std::uint32_t*>(firmware::Allocate(static_cast<std::size_t>(width_) * height_ * 4));
    return pixels_ != nullptr;
}

firmware::Area Canvas::Clip(const firmware::Area& area) const {
    firmware::Area result = area;
    if (result.x < 0) { result.width += result.x; result.x = 0; }
    if (result.y < 0) { result.height += result.y; result.y = 0; }
    if (result.x >= width_ || result.y >= height_) return {};
    if (result.width > width_ - result.x) result.width = width_ - result.x;
    if (result.height > height_ - result.y) result.height = height_ - result.y;
    if (result.width <= 0 || result.height <= 0) return {};
    return result;
}

void Canvas::Clear(const firmware::Area& area) {
    firmware::Area part = Clip(area);
    for (int y = part.y; y < part.y + part.height; y++) {
        for (int x = part.x; x < part.x + part.width; x++) pixels_[static_cast<std::size_t>(y) * width_ + x] = 0;
    }
}

void Canvas::Draw(const Picture& picture, float x, float y, float scale, float opacity) {
    if (picture.pixels == nullptr || opacity <= 0.0f || scale <= 0.0f) return;
    auto strength = static_cast<std::uint32_t>((opacity >= 1.0f ? 1.0f : opacity) * 256.0f);

    // At rest a picture is copied dot for dot; while it moves it is sampled
    // between its dots, or the motion would jump from dot to dot.
    bool still = scale == 1.0f;
    int left = still ? Floor(x + 0.5f) : Floor(x);
    int top = still ? Floor(y + 0.5f) : Floor(y);
    int right = still ? left + picture.width : Floor(x + picture.width * scale) + 1;
    int bottom = still ? top + picture.height : Floor(y + picture.height * scale) + 1;
    firmware::Area part = Clip({left, top, right - left, bottom - top});

    for (int row = part.y; row < part.y + part.height; row++) {
        std::uint32_t* line = pixels_ + static_cast<std::size_t>(row) * width_;
        for (int column = part.x; column < part.x + part.width; column++) {
            std::uint32_t pixel;
            if (still) {
                pixel = picture.pixels[static_cast<std::size_t>(row - top) * picture.width + column - left];
            } else {
                float u = (column + 0.5f - x) / scale - 0.5f;
                float v = (row + 0.5f - y) / scale - 0.5f;
                int u0 = Floor(u), v0 = Floor(v);
                auto at = [&](int px, int py) -> std::uint32_t {
                    if (px < 0 || py < 0 || px >= picture.width || py >= picture.height) return 0;
                    return picture.pixels[static_cast<std::size_t>(py) * picture.width + px];
                };
                auto du = static_cast<std::uint32_t>((u - u0) * 256.0f);
                auto dv = static_cast<std::uint32_t>((v - v0) * 256.0f);
                pixel = Mix(Mix(at(u0, v0), at(u0 + 1, v0), du), Mix(at(u0, v0 + 1), at(u0 + 1, v0 + 1), du), dv);
            }
            if (strength < 256) pixel = Scale(pixel, strength);
            if (pixel != 0) line[column] = Over(pixel, line[column]);
        }
    }
}

void Canvas::Show(const firmware::Area& area) {
    firmware::Area part = Clip(area);
    if (part.width == 0) return;
    graphics_->blt(graphics_, pixels_, efi::Blt::ToScreen, part.x, part.y, part.x, part.y, part.width, part.height,
        static_cast<std::size_t>(width_) * 4);
}

// Reading the screen back can be very slow, so it stops after a while.
bool Canvas::Capture(const firmware::Area& area, double budget) {
    constexpr int Strip = 16;
    double start = firmware::Now();
    for (int y = area.y; y < area.y + area.height; y += Strip) {
        int rows = area.y + area.height - y < Strip ? area.y + area.height - y : Strip;
        if (efi::Failed(graphics_->blt(graphics_, pixels_, efi::Blt::FromScreen, area.x, y, area.x, y, area.width, rows,
                static_cast<std::size_t>(width_) * 4))) {
            return false;
        }
        if (firmware::Now() - start > budget) return false;
    }
    return true;
}

void Canvas::FadeOutFirmwareScreen(double milliseconds) {
    const firmware::Area all{0, 0, width_, height_};
    firmware::Area area = all;
    bool captured = Capture(area, 100);
    if (!captured) {
        // Too slow for the whole screen: the logo alone is enough.
        Clear(all);
        firmware::Area logo;
        if (firmware::LogoArea(logo)) {
            area = Clip(logo);
            captured = area.width > 0 && Capture(area, 200);
        }
    }

    // Only what is not black already has to be drawn again and again.
    int left = width_, top = height_, right = 0, bottom = 0;
    if (captured) {
        for (int y = area.y; y < area.y + area.height; y++) {
            for (int x = area.x; x < area.x + area.width; x++) {
                if ((pixels_[static_cast<std::size_t>(y) * width_ + x] & 0x00FFFFFF) == 0) continue;
                if (x < left) left = x;
                if (x >= right) right = x + 1;
                if (y < top) top = y;
                if (y >= bottom) bottom = y + 1;
            }
        }
    }

    if (right > left) {
        area = {left, top, right - left, bottom - top};
        std::size_t count = static_cast<std::size_t>(area.width) * area.height;
        auto original = static_cast<std::uint32_t*>(firmware::Allocate(count * 4));
        if (original != nullptr) {
            for (int y = 0; y < area.height; y++) {
                for (int x = 0; x < area.width; x++) {
                    original[static_cast<std::size_t>(y) * area.width + x] =
                        pixels_[static_cast<std::size_t>(area.y + y) * width_ + area.x + x];
                }
            }
            double start = firmware::Now();
            for (double passed = 0; passed < milliseconds; passed = firmware::Now() - start) {
                auto left256 = static_cast<std::uint32_t>(256.0 * (1.0 - passed / milliseconds));
                for (int y = 0; y < area.height; y++) {
                    for (int x = 0; x < area.width; x++) {
                        pixels_[static_cast<std::size_t>(area.y + y) * width_ + area.x + x] =
                            Scale(original[static_cast<std::size_t>(y) * area.width + x], left256);
                    }
                }
                Show(area);
                firmware::Boot->stall(8000);
            }
        }
    }

    Clear(all);
    std::uint32_t black = 0;
    graphics_->blt(graphics_, &black, efi::Blt::Fill, 0, 0, 0, 0, width_, height_, 0);
}
