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

        private static IEasingFunction CreateEase()
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            ease.Freeze();
            return ease;
        }
    }
}
