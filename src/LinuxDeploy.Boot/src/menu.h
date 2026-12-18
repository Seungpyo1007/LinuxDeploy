// The screen: one tile for each operating system, shut down and restart.
#pragma once

#include "canvas.h"
#include "input.h"
#include "settings.h"

enum class Choice { Linux, Windows, ShutDown, Restart, Fallback };

class Menu {
public:
    Menu(const Settings& settings, const Pictures& pictures, Canvas& canvas, Input& input, float scale);

    // Shows the menu until something is chosen and leaves a black screen.
    Choice Run();

private:
    enum class Phase { Appearing, Ready, Leaving };

    firmware::Area Tile(int index) const;
    firmware::Area Button(int index) const;
    int ItemAt(int x, int y) const;
    Choice ChoiceOf(int item) const;
    void Select(int item, double now);
    void Choose(int item, double now);
    void HandleInput(double now);
    void Render(double now);
    void DrawTile(int index, double now);
    float RingX(double now) const;
    int Dots(float value) const { return static_cast<int>(value * scale_ + 0.5f); }

    const Settings& settings_;
    const Pictures& pictures_;
    Canvas& canvas_;
    Input& input_;
    float scale_;
    int tiles_;
    float originX_;
    float originY_;

    Phase phase_ = Phase::Appearing;
    double phaseStart_ = 0;
    int selected_ = 0;  // the tiles come first, then the two buttons
    float ringFrom_ = 0;
    double ringStart_ = -10000;
    int remaining_ = 0;
    double deadline_ = 0;
    bool counting_ = false;
    bool redraw_ = true;
    bool cursor_ = false;
    bool fallback_ = false;
    firmware::Area cursorArea_{};
};
