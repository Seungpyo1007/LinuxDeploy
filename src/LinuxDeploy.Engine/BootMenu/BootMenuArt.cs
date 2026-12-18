using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LinuxDeploy.Engine.Localization;

namespace LinuxDeploy.Engine.BootMenu
{
    /// <summary>
    /// Draws the pictures of the boot menu and packs them into the file the
    /// boot menu reads. Drawing happens here because Windows has fonts for
    /// every language and the firmware has none.
    /// </summary>
    public static class BootMenuArt
    {
        /// <summary>First eight bytes of the file, with a final zero.</summary>
        public const string Magic = "LDMENU1\0";

        /// <summary>Stored size of the pictures; a screen 3200 dots high shows them as they are.</summary>
        public const int Scale = 4;

        /// <summary>Longest countdown there is a text for.</summary>
        public const int MaxCountdown = 9;

        // The numbers are shared with settings.h of the boot menu.
        private const uint LinuxIcon = 1;
        private const uint WindowsIcon = 2;
        private const uint LinuxName = 3;
        private const uint WindowsName = 4;
        private const uint Ring = 5;
        private const uint ButtonRing = 6;
        private const uint ShutDown = 7;
        private const uint Restart = 8;
        private const uint Cursor = 9;
        private const uint Countdown = 100;

        private const int TileWidth = 224;
        private const int TileHeight = 212;
        private const int ButtonWidth = 96;
        private const int ButtonHeight = 64;

        private const string ArchLogo =
            "M64 22C58 38 52 50 26 102C40 93 49 89 55 87C53 76 57 69 64 69S75 76 73 87C79 89 88 93 102 102C76 50 70 38 64 22Z";

        private const string WindowsLogo = "M31 29H47V45H31Z M49 29H65V45H49Z M31 47H47V63H31Z M49 47H65V63H49Z";

        private static readonly FontFamily Fonts = new FontFamily("Segoe UI, Malgun Gothic, Yu Gothic UI");

        private sealed class Sprite
        {
            public uint Id;
            public int Width;
            public int Height;

            // Null for a picture with its own colours; otherwise only the
            // shape is stored and the boot menu fills it with this colour.
            public Color? Colour;
            public Action<DrawingContext> Draw;
        }

        /// <summary>The content of menu.bin, with texts in the current language.</summary>
        public static byte[] Build(string linuxName)
        {
            byte[] result = null;
            ExceptionDispatchInfo failure = null;

            // Windows wants drawing on a thread of this kind; the installer
            // runs on another one.
            var thread = new Thread(() =>
            {
                try
                {
                    result = Pack(Sprites(linuxName));
                }
                catch (Exception error)
                {
                    failure = ExceptionDispatchInfo.Capture(error);
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            failure?.Throw();
            return result;
        }

        private static IEnumerable<Sprite> Sprites(string linuxName)
        {
            Color white = Color.FromRgb(0xEC, 0xEC, 0xEC);
            Color button = Color.FromRgb(0xD1, 0xD1, 0xD6);
            Color hint = Color.FromRgb(0x98, 0x98, 0x9D);
            Color outline = Color.FromRgb(0x5A, 0x5A, 0x5E);

            yield return new Sprite { Id = LinuxIcon, Width = 96, Height = 104, Draw = context => DrawDisk(context, true) };
            yield return new Sprite { Id = WindowsIcon, Width = 96, Height = 104, Draw = context => DrawDisk(context, false) };
            yield return Label(LinuxName, linuxName, white);
            yield return Label(WindowsName, "Windows", white);
            yield return Outline(Ring, TileWidth, TileHeight, 20, 2, outline);
            yield return Outline(ButtonRing, ButtonWidth, ButtonHeight, 12, 2, outline);
            yield return Button(ShutDown, L.T("Boot_ShutDown"), "M13 3.5V12 M8 5.8A9.2 9.2 0 1 0 18 5.8", button);
            yield return Button(Restart, L.T("Boot_Restart"), "M21.8 13A8.8 8.8 0 1 1 18.6 6.2 M18.8 2.6V6.6H14.8", button);
            yield return new Sprite { Id = Cursor, Width = 16, Height = 24, Draw = DrawCursor };
            for (int seconds = 1; seconds <= MaxCountdown; seconds++)
            {
                string text = L.F("Boot_Countdown", seconds);
                yield return new Sprite
                {
                    Id = Countdown + (uint)seconds, Width = TileWidth, Height = 20, Colour = hint,
                    Draw = context => DrawText(context, text, 13, FontWeights.Normal, TileWidth, 10),
                };
            }
        }

        private static Sprite Label(uint id, string text, Color colour)
        {
            return new Sprite
            {
                Id = id, Width = TileWidth, Height = 20, Colour = colour,
                Draw = context => DrawText(context, text, 15, FontWeights.SemiBold, TileWidth, 10),
            };
        }

        private static Sprite Outline(uint id, int width, int height, double radius, double thickness, Color colour)
        {
            return new Sprite
            {
                Id = id, Width = width, Height = height, Colour = colour,
                Draw = context => context.DrawRoundedRectangle(null, new Pen(Brushes.White, thickness),
                    new Rect(thickness / 2, thickness / 2, width - thickness, height - thickness),
                    radius - (thickness / 2), radius - (thickness / 2)),
            };
        }

        private static Sprite Button(uint id, string text, string symbol, Color colour)
        {
            return new Sprite
            {
                Id = id, Width = ButtonWidth, Height = ButtonHeight, Colour = colour,
                Draw = context =>
                {
                    var pen = new Pen(Brushes.White, 1.6)
                    {
                        StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round,
                    };
                    context.PushTransform(new TranslateTransform((ButtonWidth - 26) / 2.0, 7));
                    context.DrawGeometry(null, pen, Geometry.Parse(symbol));
                    context.Pop();
                    DrawText(context, text, 13, FontWeights.Normal, ButtonWidth - 8, 48, ButtonWidth / 2.0);
                },
            };
        }

        // A disk seen from the front, with the system's mark pressed into it.
        private static void DrawDisk(DrawingContext context, bool linux)
        {
            var top = new LinearGradientBrush(Color.FromRgb(0xD9, 0xD9, 0xDB), Color.FromRgb(0xAE, 0xAE, 0xB2), 90);
            var front = new LinearGradientBrush(Color.FromRgb(0x8B, 0x8B, 0x90), Color.FromRgb(0x5D, 0x5D, 0x62), 90);
            var mark = new SolidColorBrush(Color.FromRgb(0x6C, 0x6C, 0x71));
            context.DrawGeometry(front, null, Geometry.Parse("M6 80H90V94Q90 102 82 102H14Q6 102 6 94Z"));
            context.DrawRoundedRectangle(top, null, new Rect(6, 2, 84, 88), 9, 9);
            context.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF5)), 1), new Point(15, 2.5), new Point(81, 2.5));
            context.DrawEllipse(new SolidColorBrush(Color.FromRgb(0xD7, 0xF5, 0xDC)), null, new Point(80, 96), 1.6, 1.6);
            if (linux)
            {
                context.PushTransform(new MatrixTransform(0.44, 0, 0, 0.44, 20, 17));
                context.DrawGeometry(mark, null, Geometry.Parse(ArchLogo));
                context.Pop();
            }
            else
            {
                context.DrawGeometry(mark, null, Geometry.Parse(WindowsLogo));
            }
        }

        private static void DrawCursor(DrawingContext context)
        {
            context.DrawGeometry(Brushes.White, new Pen(Brushes.Black, 1) { LineJoin = PenLineJoin.Round },
                Geometry.Parse("M1 1V17L5 13.4L7.6 19.4L10.2 18.3L7.6 12.4H13Z"));
        }

        // Centred on one line; a text too long for its place is made smaller.
        private static void DrawText(DrawingContext context, string text, double size, FontWeight weight, double width,
            double middle, double? centre = null)
        {
            var typeface = new Typeface(Fonts, FontStyles.Normal, weight, FontStretches.Normal);
            var line = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, size,
                Brushes.White, Scale);
            if (line.Width > width)
            {
                line.SetFontSize(size * width / line.Width);
            }

            context.DrawText(line, new Point((centre ?? width / 2) - (line.Width / 2), middle - (line.Height / 2)));
        }

        private static byte[] Pack(IEnumerable<Sprite> sprites)
        {
            var all = new List<Sprite>(sprites);
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(Encoding.ASCII.GetBytes(Magic));
                writer.Write((uint)Scale);
                writer.Write((uint)all.Count);
                foreach (Sprite sprite in all)
                {
                    int width = sprite.Width * Scale;
                    int height = sprite.Height * Scale;
                    byte[] dots = Render(sprite, width, height);
                    writer.Write(sprite.Id);
                    writer.Write((uint)width);
                    writer.Write((uint)height);
                    if (sprite.Colour is Color colour)
                    {
                        writer.Write(1u);
                        writer.Write(((uint)colour.R << 16) | ((uint)colour.G << 8) | colour.B);
                        var shape = new byte[width * height];
                        for (int i = 0; i < shape.Length; i++)
                        {
                            shape[i] = dots[(i * 4) + 3];
                        }

                        writer.Write(shape);
                    }
                    else
                    {
                        writer.Write(4u);
                        writer.Write(0u);
                        writer.Write(dots);
                    }
                }

                writer.Flush();
                return stream.ToArray();
            }
        }

        private static byte[] Render(Sprite sprite, int width, int height)
        {
            var visual = new DrawingVisual();
            using (DrawingContext context = visual.RenderOpen())
            {
                sprite.Draw(context);
            }

            var bitmap = new RenderTargetBitmap(width, height, 96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            var dots = new byte[width * height * 4];
            bitmap.CopyPixels(dots, width * 4, 0);
            return dots;
        }
    }
}
