using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using LinuxDeploy.App.Localization;
using LinuxDeploy.App.Wizard;

namespace LinuxDeploy.App.Views
{
    /// <summary>
    /// Welcome and introduction shown over the wizard: language, three
    /// explanation pages and the choice between simple and advanced mode.
    /// </summary>
    public partial class OnboardingView : UserControl
    {
        private const double PageSlide = 40;
        private const double PageRise = 16;
        private const int PageStaggerMs = 70;
        private const int PageEnterMs = 420;
        private const double DotSize = 8;
        private const double ActiveDotWidth = 24;

        private static readonly Brush IdleDotBrush = new SolidColorBrush(Color.FromRgb(0xC8, 0xC8, 0xC8));

        private readonly Panel[] _pages;
        private readonly List<Border> _dots = new List<Border>();

        // Each entry stops one repeating animation.
        private readonly List<Action> _pageLoops = new List<Action>();
        private readonly List<Action> _backdropLoops = new List<Action>();

        private int _page;
        private bool _syncing;

        public OnboardingView()
        {
            InitializeComponent();

            _pages = new Panel[] { Page0, Page1, Page2, Page3, Page4 };
            foreach (Panel unused in _pages)
            {
                var dot = new Border
                {
                    Width = DotSize,
                    Height = DotSize,
                    CornerRadius = new CornerRadius(DotSize / 2),
                    Margin = new Thickness(4, 0, 4, 0),
                    Background = IdleDotBrush,
                };
                _dots.Add(dot);
                Dots.Children.Add(dot);
            }

            Localizer.Instance.LanguageChanged += (sender, e) => UpdateButtons();
        }

        /// <summary>Raised when the user leaves the introduction for the wizard.</summary>
        public event EventHandler Finished;

        public bool SimpleMode => ModeSimple.IsChecked == true;

        /// <summary>Shows the introduction from its first page.</summary>
        public void Open(bool simpleMode)
        {
            _syncing = true;
            ModeSimple.IsChecked = simpleMode;
            ModeAdvanced.IsChecked = !simpleMode;
            foreach (RadioButton chip in LanguagePanel.Children)
            {
                chip.IsChecked = (string)chip.Tag == Localizer.Instance.Language;
            }

            _syncing = false;

            BeginAnimation(OpacityProperty, null);
            Opacity = 1;
            Visibility = Visibility.Visible;

            StartBackdrop();
            _page = 0;
            UpdateButtons();
            UpdateDots();
            Reveal(0, 0);
            IntroNextButton.Focus();
        }

        private void OnNext(object sender, RoutedEventArgs e)
        {
            if (_page == _pages.Length - 1)
            {
                Finish();
            }
            else
            {
                GoTo(_page + 1);
            }
        }

        private void OnBack(object sender, RoutedEventArgs e)
        {
            GoTo(_page - 1);
        }

        // Skipping still stops at the last page, because it asks for a decision.
        private void OnSkip(object sender, RoutedEventArgs e)
        {
            GoTo(_pages.Length - 1);
        }

        private void OnLanguageChecked(object sender, RoutedEventArgs e)
        {
            if (!_syncing)
            {
                Localizer.Instance.Language = (string)((RadioButton)sender).Tag;
            }
        }

        private void GoTo(int index)
        {
            int direction = index > _page ? 1 : -1;
            Panel old = _pages[_page];
            StopLoops(_pageLoops);

            _page = index;
            UpdateButtons();
            UpdateDots();

            Motion.Leave(old, -direction * PageSlide, () =>
            {
                // A later click may already have moved on to another page.
                if (_page == index)
                {
                    Reveal(index, direction);
                }
            });
        }

        // Shows one page: its parts come in one after another, then the
        // page's own illustration starts moving.
        private void Reveal(int index, int direction)
        {
            Panel page = _pages[index];
            foreach (Panel other in _pages)
            {
                if (!ReferenceEquals(other, page))
                {
                    other.Visibility = Visibility.Collapsed;
                }
            }

            page.BeginAnimation(OpacityProperty, null);
            page.Opacity = 1;
            page.RenderTransform = Transform.Identity;
            page.Visibility = Visibility.Visible;

            int position = 0;
            foreach (FrameworkElement part in page.Children)
            {
                Motion.Enter(part, direction * PageSlide, direction == 0 ? PageRise : 0,
                    position * PageStaggerMs, PageEnterMs);
                position++;
            }

            switch (index)
            {
                case 0:
                    Motion.Pop(PenguinMark, 120);
                    Loop(_pageLoops, PenguinBob, TranslateTransform.YProperty, Sway(4, -6, 2.6));
                    break;
                case 1:
                    // The highlight moves between the two systems, like choosing at startup.
                    Loop(_pageLoops, RingLinux, OpacityProperty, Blink(true));
                    Loop(_pageLoops, RingWindows, OpacityProperty, Blink(false));
                    break;
                case 2:
                    GrowLinux();
                    break;
                case 3:
                    Motion.Enter(StepRow1, 0, 14, 260, 380);
                    Motion.Enter(StepRow2, 0, 14, 480, 380);
                    Motion.Enter(StepRow3, 0, 14, 700, 380);
                    Motion.Enter(StepNotice, 0, 0, 980, 380);
                    break;
            }
        }

        private void GrowLinux()
        {
            LinuxGrow.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            if (!Motion.Enabled)
            {
                LinuxGrow.ScaleX = 1;
                Motion.Enter(LinuxLabel, 0, 0);
                return;
            }

            // The base value is 0 so nothing shows before the delayed start.
            LinuxGrow.ScaleX = 0;
            LinuxGrow.BeginAnimation(ScaleTransform.ScaleXProperty,
                new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(900))
                {
                    BeginTime = TimeSpan.FromMilliseconds(520),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
                });
            Motion.Enter(LinuxLabel, 0, 0, 1250, 300);
        }

        private void Finish()
        {
            StopLoops(_pageLoops);
            StopLoops(_backdropLoops);
            Finished?.Invoke(this, EventArgs.Empty);
            Motion.Leave(this, 0, () => Visibility = Visibility.Collapsed, 260);
        }

        private void UpdateButtons()
        {
            bool isLast = _page == _pages.Length - 1;
            IntroBackButton.Visibility = _page == 0 ? Visibility.Hidden : Visibility.Visible;
            IntroSkipButton.Visibility = isLast ? Visibility.Hidden : Visibility.Visible;
            IntroNextButton.Content = L.T(isLast ? "Button_Start" : "Button_Next");
        }

        private void UpdateDots()
        {
            for (int i = 0; i < _dots.Count; i++)
            {
                bool active = i == _page;
                Border dot = _dots[i];
                double width = active ? ActiveDotWidth : DotSize;
                dot.Background = active ? (Brush)FindResource("AccentBrush") : IdleDotBrush;

                if (Motion.Enabled)
                {
                    dot.BeginAnimation(WidthProperty, new DoubleAnimation(width, TimeSpan.FromMilliseconds(220))
                    {
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                    });
                }
                else
                {
                    dot.Width = width;
                }
            }
        }

        private void StartBackdrop()
        {
            StopLoops(_backdropLoops);
            Drift(BlobBlue, 46, 30, 11);
            Drift(BlobPeach, -40, -34, 13);
            Drift(BlobViolet, -30, 38, 9);
        }

        private void Drift(Ellipse blob, double x, double y, double seconds)
        {
            var shift = new TranslateTransform();
            blob.RenderTransform = shift;
            Loop(_backdropLoops, shift, TranslateTransform.XProperty, Sway(-x, x, seconds));
            Loop(_backdropLoops, shift, TranslateTransform.YProperty, Sway(-y, y, seconds * 1.3));
        }

        private static void Loop(List<Action> loops, IAnimatable target, DependencyProperty property,
            AnimationTimeline animation)
        {
            if (!Motion.Enabled)
            {
                return;
            }

            target.BeginAnimation(property, animation);
            loops.Add(() => target.BeginAnimation(property, null));
        }

        private static void StopLoops(List<Action> loops)
        {
            foreach (Action stop in loops)
            {
                stop();
            }

            loops.Clear();
        }

        private static DoubleAnimation Sway(double from, double to, double seconds)
        {
            return new DoubleAnimation(from, to, TimeSpan.FromSeconds(seconds))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            };
        }

        // Opacity that holds, cross-fades to the other state, holds and returns.
        private static DoubleAnimationUsingKeyFrames Blink(bool startsOn)
        {
            double on = startsOn ? 1 : 0;
            double off = 1 - on;
            var animation = new DoubleAnimationUsingKeyFrames
            {
                Duration = TimeSpan.FromSeconds(4.4),
                RepeatBehavior = RepeatBehavior.Forever,
            };
            AddFrame(animation, on, 0);
            AddFrame(animation, on, 1.8);
            AddFrame(animation, off, 2.2);
            AddFrame(animation, off, 4.0);
            AddFrame(animation, on, 4.4);
            return animation;
        }

        private static void AddFrame(DoubleAnimationUsingKeyFrames animation, double value, double seconds)
        {
            animation.KeyFrames.Add(
                new LinearDoubleKeyFrame(value, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(seconds))));
        }
    }
}
