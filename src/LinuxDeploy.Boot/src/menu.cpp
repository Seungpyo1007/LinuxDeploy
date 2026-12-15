#include "menu.h"

namespace {

// Sizes are dots on a screen 1280 wide and 800 high, as in the design.
constexpr float DesignWidth = 1280, DesignHeight = 800;
constexpr float TileWidth = 224, TileHeight = 212, TileGap = 16, TileTop = 270;
constexpr float IconTop = 36, NameTop = 164;
constexpr float HintTop = 230, HintHeight = 20;
constexpr float ButtonWidth = 96, ButtonHeight = 64, ButtonGap = 8, ButtonTop = 706;

// Times in milliseconds.
constexpr double Stagger = 90, TileFade = 380, TileMove = 520, AppearFor = 550;
constexpr double RingFade = 260, RingLeave = 160, RingSlide = 280, BarFade = 300;
constexpr double OthersFade = 260, ChosenHold = 420, ChosenFade = 260;

float Clamp(double value) { return value <= 0 ? 0.0f : value >= 1 ? 1.0f : static_cast<float>(value); }

// The same curve as cubic-bezier() in a style sheet.
float Bezier(float x1, float y1, float x2, float y2, float x) {
    if (x <= 0) return 0;
    if (x >= 1) return 1;
    auto along = [](float a, float b, float t) {
        float u = 1 - t;
        return 3 * u * u * t * a + 3 * u * t * t * b + t * t * t;
    };
    float low = 0, high = 1;
    for (int i = 0; i < 16; i++) {
        float middle = (low + high) / 2;
        if (along(x1, x2, middle) < x) low = middle;
        else high = middle;
    }
    return along(y1, y2, (low + high) / 2);
}

float EaseOut(double progress) { return Bezier(0, 0, 0.58f, 1, Clamp(progress)); }
float Settle(double progress) { return Bezier(0.2f, 0.8f, 0.2f, 1, Clamp(progress)); }

bool Inside(const firmware::Area& area, int x, int y) {
    return x >= area.x && y >= area.y && x < area.x + area.width && y < area.y + area.height;
}

}  // namespace

Menu::Menu(const Settings& settings, const Pictures& pictures, Canvas& canvas, Input& input, float scale)
    : settings_(settings), pictures_(pictures), canvas_(canvas), input_(input), scale_(scale),
      tiles_(settings.hasWindows ? 2 : 1),
      originX_((canvas.Width() - DesignWidth * scale) / 2),
      originY_((canvas.Height() - DesignHeight * scale) / 2) {}

firmware::Area Menu::Tile(int index) const {
    float row = tiles_ * TileWidth + (tiles_ - 1) * TileGap;
    float left = (DesignWidth - row) / 2 + index * (TileWidth + TileGap);
    return {static_cast<int>(originX_ + left * scale_ + 0.5f), static_cast<int>(originY_ + TileTop * scale_ + 0.5f),
        Dots(TileWidth), Dots(TileHeight)};
}

firmware::Area Menu::Button(int index) const {
    float left = (DesignWidth - 2 * ButtonWidth - ButtonGap) / 2 + index * (ButtonWidth + ButtonGap);
    return {static_cast<int>(originX_ + left * scale_ + 0.5f), static_cast<int>(originY_ + ButtonTop * scale_ + 0.5f),
        Dots(ButtonWidth), Dots(ButtonHeight)};
}

int Menu::ItemAt(int x, int y) const {
    for (int i = 0; i < tiles_; i++) {
        if (Inside(Tile(i), x, y)) return i;
    }
    for (int i = 0; i < 2; i++) {
        if (Inside(Button(i), x, y)) return tiles_ + i;
    }
    return -1;
}

Choice Menu::ChoiceOf(int item) const {
    if (fallback_) return Choice::Fallback;
    if (item == 0) return Choice::Linux;
    if (item < tiles_) return Choice::Windows;
    return item == tiles_ ? Choice::ShutDown : Choice::Restart;
}

float Menu::RingX(double now) const {
    auto target = static_cast<float>(Tile(selected_ < tiles_ ? selected_ : 0).x);
    return ringFrom_ + (target - ringFrom_) * Settle((now - ringStart_) / RingSlide);
}

void Menu::Select(int item, double now) {
    if (item == selected_) return;
    float from = RingX(now);
    bool slides = selected_ < tiles_ && item < tiles_;
    selected_ = item;
    ringFrom_ = from;
    ringStart_ = slides ? now : now - RingSlide;
    redraw_ = true;
}

void Menu::Choose(int item, double now) {
    Select(item, now);
    counting_ = false;
    phase_ = Phase::Leaving;
    phaseStart_ = now;
}

void Menu::HandleInput(double now) {
    for (Key key = input_.ReadKey(); key != Key::None; key = input_.ReadKey()) {
        counting_ = false;
        redraw_ = true;
        bool onButton = selected_ >= tiles_;
        int first = onButton ? tiles_ : 0;
        int last = onButton ? tiles_ + 1 : tiles_ - 1;
        switch (key) {
            case Key::Left:
                if (selected_ > first) Select(selected_ - 1, now);
                break;
            case Key::Right:
                if (selected_ < last) Select(selected_ + 1, now);
                break;
            case Key::Down:
                if (!onButton) Select(tiles_, now);
                break;
            case Key::Up:
                if (onButton) Select(0, now);
                break;
            case Key::Choose:
                Choose(selected_, now);
                return;
            case Key::Fallback:
                // Esc: a way into the ordinary boot loader and its repair entries.
                if (settings_.fallback != nullptr) {
                    fallback_ = true;
                    Choose(selected_, now);
                    return;
                }
                break;
            default:
                break;
        }
    }

    PointerEvent pointer = input_.ReadPointer();
    int item = ItemAt(input_.X(), input_.Y());
    if (pointer.pressed) {
        counting_ = false;
        redraw_ = true;
        if (item >= 0) Choose(item, now);
    } else if (pointer.moved) {
        cursor_ = true;
        redraw_ = true;
        if (item >= 0 && item != selected_) {
            counting_ = false;
            Select(item, now);
        }
    }
}

void Menu::DrawTile(int index, double now) {
    float opacity = 1, move = 1;
    double passed = now - phaseStart_;
    if (phase_ == Phase::Appearing) {
        opacity = EaseOut((passed - index * Stagger) / TileFade);
    } else if (phase_ == Phase::Leaving) {
        // What was chosen stays a moment longer than the rest.
        opacity = index == selected_ && !fallback_ ? 1 - EaseOut((passed - ChosenHold) / ChosenFade)
                                                   : 1 - EaseOut(passed / OthersFade);
    }
    if (phase_ != Phase::Leaving) {
        // The second tile is still on its last bit of the way when the menu
        // is ready.
        double sinceStart = phase_ == Phase::Appearing ? passed : passed + AppearFor;
        move = Settle((sinceStart - index * Stagger) / TileMove);
    }

    firmware::Area tile = Tile(index);
    float size = move >= 1 ? 1.0f : 0.92f + 0.08f * move;
    float centerX = tile.x + tile.width / 2.0f;
    float centerY = tile.y + tile.height / 2.0f + (1 - move) * 18 * scale_;
    auto place = [&](const Picture& picture, float top) {
        canvas_.Draw(picture, centerX - picture.width * size / 2,
            centerY + (top * scale_ - tile.height / 2.0f) * size, size, opacity);
    };
    place(index == 0 ? pictures_.linuxIcon : pictures_.windowsIcon, IconTop);
    place(index == 0 ? pictures_.linuxName : pictures_.windowsName, NameTop);
}

void Menu::Render(double now) {
    double passed = now - phaseStart_;
    firmware::Area first = Tile(0), last = Tile(tiles_ - 1);
    int margin = Dots(24);
    firmware::Area row{first.x - margin, first.y - margin, last.x + last.width - first.x + 2 * margin,
        Dots(HintTop + HintHeight) + 2 * margin};
    firmware::Area left = Button(0), right = Button(1);
    firmware::Area bar{left.x, left.y, right.x + right.width - left.x, left.height};
    firmware::Area oldCursor = cursorArea_;

    canvas_.Clear(oldCursor);
    canvas_.Clear(row);
    canvas_.Clear(bar);

    float ring = 0, buttons = 0;
    if (phase_ == Phase::Ready) {
        ring = EaseOut(passed / RingFade);
        buttons = EaseOut(passed / BarFade);
    } else if (phase_ == Phase::Leaving) {
        ring = 1 - EaseOut(passed / RingLeave);
        buttons = 1 - EaseOut(passed / OthersFade);
    }

    if (selected_ < tiles_) {
        float x = RingX(now);
        canvas_.Draw(pictures_.ring, x, static_cast<float>(first.y), 1, ring);
        if (counting_ && remaining_ >= 1 && remaining_ <= MaxCountdown) {
            const Picture& hint = pictures_.countdown[remaining_];
            canvas_.Draw(hint, x + (first.width - hint.width) / 2.0f, first.y + HintTop * scale_, 1, ring);
        }
    } else {
        firmware::Area button = Button(selected_ - tiles_);
        canvas_.Draw(pictures_.buttonRing, static_cast<float>(button.x), static_cast<float>(button.y), 1, ring);
    }
    for (int i = 0; i < tiles_; i++) DrawTile(i, now);
    canvas_.Draw(pictures_.shutDown, static_cast<float>(left.x), static_cast<float>(left.y), 1, buttons);
    canvas_.Draw(pictures_.restart, static_cast<float>(right.x), static_cast<float>(right.y), 1, buttons);

    cursorArea_ = {};
    if (cursor_ && phase_ == Phase::Ready && pictures_.cursor.pixels != nullptr) {
        cursorArea_ = {input_.X(), input_.Y(), pictures_.cursor.width, pictures_.cursor.height};
        canvas_.Draw(pictures_.cursor, static_cast<float>(cursorArea_.x), static_cast<float>(cursorArea_.y), 1, 1);
    }

    canvas_.Show(row);
    canvas_.Show(bar);
    canvas_.Show(oldCursor);
    canvas_.Show(cursorArea_);
}

Choice Menu::Run() {
    ringFrom_ = static_cast<float>(Tile(0).x);
    phaseStart_ = firmware::Now();
    for (;;) {
        double now = firmware::Now();
        if (phase_ == Phase::Appearing && now - phaseStart_ >= AppearFor) {
            phase_ = Phase::Ready;
            phaseStart_ = now;
            remaining_ = settings_.timeout;
            counting_ = remaining_ > 0;
            deadline_ = now + 1000;
        }
        if (phase_ == Phase::Ready) HandleInput(now);
        if (phase_ == Phase::Ready && counting_ && now >= deadline_) {
            deadline_ += 1000;
            redraw_ = true;
            if (--remaining_ <= 0) Choose(selected_, now);
        }

        double passed = now - phaseStart_;
        bool moving = phase_ != Phase::Ready || passed < BarFade + 100 || now - ringStart_ < RingSlide + 50;
        if (moving || redraw_) {
            redraw_ = false;
            Render(now);
        }
        if (phase_ == Phase::Leaving && passed >= ChosenHold + ChosenFade) return ChoiceOf(selected_);

        // About sixty pictures a second.
        double used = firmware::Now() - now;
        if (used < 16) firmware::Boot->stall(static_cast<std::size_t>((16 - used) * 1000));
    }
}
