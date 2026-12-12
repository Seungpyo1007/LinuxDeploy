using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace LinuxDeploy.App.Wizard
{
    /// <summary>Entrance animations shared by the wizard screens.</summary>
    public static class Motion
    {
        public const int StepDurationMs = 220;
        public const int StaggerMs = 50;

        private static readonly IEasingFunction EaseOut = CreateEase();

        /// <summary>
        /// False when the user turned off animations in Windows, in which
        /// case elements simply appear.
        /// </summary>
        public static bool Enabled => SystemParameters.ClientAreaAnimation;

        /// <summary>
        /// Fades <paramref name="element"/> in while it moves from the given
        /// offset to its resting position.
        /// </summary>
        public static void Enter(FrameworkElement element, double fromX, double fromY,
            int delayMs = 0, int durationMs = StepDurationMs)
        {
            if (!Enabled)
            {
                element.BeginAnimation(UIElement.OpacityProperty, null);
                element.RenderTransform = Transform.Identity;
                element.Opacity = 1;
                return;
            }

            var begin = TimeSpan.FromMilliseconds(delayMs);
            var duration = new Duration(TimeSpan.FromMilliseconds(durationMs));

            // The base value stays 0 so a delayed element is invisible until
            // its animation starts; the finished animation holds it at 1.
            element.Opacity = 0;
            element.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(0, 1, duration) { BeginTime = begin, EasingFunction = EaseOut });

            var shift = new TranslateTransform(fromX, fromY);
            element.RenderTransform = shift;
            if (fromX != 0)
            {
                shift.BeginAnimation(TranslateTransform.XProperty,
                    new DoubleAnimation(fromX, 0, duration) { BeginTime = begin, EasingFunction = EaseOut });
            }

            if (fromY != 0)
            {
                shift.BeginAnimation(TranslateTransform.YProperty,
                    new DoubleAnimation(fromY, 0, duration) { BeginTime = begin, EasingFunction = EaseOut });
            }
        }

        /// <summary>Fades <paramref name="element"/> in while it grows past its size and settles.</summary>
        public static void Pop(FrameworkElement element, int delayMs = 0, int durationMs = 520)
        {
            if (!Enabled)
            {
                element.BeginAnimation(UIElement.OpacityProperty, null);
                element.RenderTransform = Transform.Identity;
                element.Opacity = 1;
                return;
            }

            var begin = TimeSpan.FromMilliseconds(delayMs);
            var duration = new Duration(TimeSpan.FromMilliseconds(durationMs));
            var overshoot = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.6 };

            element.Opacity = 0;
            element.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(0, 1, new Duration(TimeSpan.FromMilliseconds(durationMs / 2)))
                {
                    BeginTime = begin,
                });

            var scale = new ScaleTransform(0.6, 0.6);
            element.RenderTransformOrigin = new Point(0.5, 0.5);
            element.RenderTransform = scale;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,
                new DoubleAnimation(0.6, 1, duration) { BeginTime = begin, EasingFunction = overshoot });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty,
                new DoubleAnimation(0.6, 1, duration) { BeginTime = begin, EasingFunction = overshoot });
        }

        /// <summary>
        /// Fades <paramref name="element"/> out while it moves by
        /// <paramref name="toX"/>, then calls <paramref name="done"/>.
        /// </summary>
        public static void Leave(FrameworkElement element, double toX, Action done, int durationMs = 170)
        {
            if (!Enabled)
            {
                done();
                return;
            }

            var duration = new Duration(TimeSpan.FromMilliseconds(durationMs));
            var fade = new DoubleAnimation(0, duration);
            fade.Completed += (sender, e) => done();

            if (toX != 0)
            {
                var shift = new TranslateTransform();
                element.RenderTransform = shift;
                shift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, toX, duration));
            }

            element.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        private static IEasingFunction CreateEase()
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            ease.Freeze();
            return ease;
        }
    }
}
