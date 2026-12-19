using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace ClipboardWin
{
    internal static class Theme
    {
        public static readonly FontFamily UiFont = new FontFamily("Microsoft YaHei UI");
        public static readonly FontFamily IconFont = new FontFamily("Segoe MDL2 Assets");

        public const string GlyphSearch = "\uE721";
        public const string GlyphCopy = "\uE8C8";
        public const string GlyphSettings = "\uE713";
        public const string GlyphMenu = "\uE700";
        public const string GlyphCards = "\uE8A9";
        public const string GlyphList = "\uE8FD";
        public const string GlyphDoc = "\uE7C3";
        public const string GlyphImage = "\uEB9F";
        public const string GlyphPin = "\uE840";
        public const string GlyphEdit = "\uE70F";
        public const string GlyphClipboard = "\uE77F";

        public static readonly Brush WindowBg = B("FFFFFF");
        public static readonly Brush BodyBg = B("F6F6F8");
        public static readonly Brush Line = B("ECECF0");
        public static readonly Brush TextPrimary = B("1F1F23");
        public static readonly Brush TextSecondary = B("80808A");
        public static readonly Brush TextMuted = B("9B9BA4");
        public static readonly Brush HoverBg = B("F1F1F5");
        public static readonly Brush White = Brushes.White;

        public static SolidColorBrush B(string hex)
        {
            SolidColorBrush b = new SolidColorBrush(C(hex));
            b.Freeze();
            return b;
        }

        public static SolidColorBrush BA(string hex, double alpha)
        {
            Color c = C(hex);
            c.A = (byte)Math.Max(0, Math.Min(255, (int)(alpha * 255)));
            SolidColorBrush b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        public static Color C(string hex)
        {
            return (Color)ColorConverter.ConvertFromString("#" + hex);
        }

        public static Color Mix(Color a, Color b, double t)
        {
            return Color.FromArgb(
                (byte)(a.A + (b.A - a.A) * t),
                (byte)(a.R + (b.R - a.R) * t),
                (byte)(a.G + (b.G - a.G) * t),
                (byte)(a.B + (b.B - a.B) * t));
        }

        public static Color Darken(Color c, double amount)
        {
            return Color.FromRgb(
                (byte)(c.R * (1 - amount)),
                (byte)(c.G * (1 - amount)),
                (byte)(c.B * (1 - amount)));
        }

        public static DropShadowEffect CardShadow(bool selected, Color accent)
        {
            DropShadowEffect e = new DropShadowEffect();
            e.BlurRadius = selected ? 18 : 10;
            e.ShadowDepth = selected ? 4 : 2;
            e.Opacity = selected ? 0.28 : 0.10;
            e.Color = selected ? accent : Colors.Black;
            return e;
        }

        public static Color KindColor(ClipKind kind)
        {
            switch (kind)
            {
                case ClipKind.Image: return C("F3A93C");
                case ClipKind.Files: return C("6FA9DE");
                case ClipKind.Rich: return C("79BE7C");
                default: return C("79BE7C");
            }
        }

        public static Color KindSoft(ClipKind kind)
        {
            switch (kind)
            {
                case ClipKind.Image: return C("FDF0DA");
                case ClipKind.Files: return C("E8F1FB");
                default: return C("E9F6E9");
            }
        }

        public static Color KindDeep(ClipKind kind)
        {
            switch (kind)
            {
                case ClipKind.Image: return C("B77616");
                case ClipKind.Files: return C("3A76A8");
                default: return C("3E8E45");
            }
        }

        public static string KindName(ClipKind kind)
        {
            switch (kind)
            {
                case ClipKind.Image: return "图片";
                case ClipKind.Files: return "文件";
                case ClipKind.Rich: return "富文本";
                default: return "纯文本";
            }
        }

        public static string Ago(DateTime time)
        {
            TimeSpan d = DateTime.Now - time;
            if (d.TotalSeconds < 45) return "刚刚";
            if (d.TotalMinutes < 60) return Math.Max(1, (int)d.TotalMinutes) + "分钟前";
            if (d.TotalHours < 24) return (int)d.TotalHours + "小时前";
            if (d.TotalDays < 30) return (int)d.TotalDays + "天前";
            return time.ToString("yyyy-MM-dd");
        }

        public static string FormatSize(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.#") + " KB";
            return (bytes / (1024.0 * 1024.0)).ToString("0.##") + " MB";
        }

        public static string Preview(string text, int max)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string s = text.Replace("\r\n", "\n").Replace('\r', '\n').Replace('\t', ' ');
            s = s.Trim();
            if (s.Length > max) s = s.Substring(0, max).TrimEnd() + "…";
            return s;
        }

        public static string ShortName(string app)
        {
            if (string.IsNullOrEmpty(app)) return "";
            string s = app.Trim();
            if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s = s.Substring(0, s.Length - 4);
            return s;
        }
    }

    internal static class Ui
    {
        public static TextBlock Text(string text, double size, Brush fg)
        {
            return Text(text, size, fg, FontWeights.Normal);
        }

        public static TextBlock Text(string text, double size, Brush fg, FontWeight weight)
        {
            TextBlock t = new TextBlock();
            t.Text = text;
            t.FontSize = size;
            t.Foreground = fg;
            t.FontWeight = weight;
            t.FontFamily = Theme.UiFont;
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            t.VerticalAlignment = VerticalAlignment.Center;
            return t;
        }

        public static TextBlock Glyph(string glyph, double size, Brush fg)
        {
            TextBlock t = new TextBlock();
            t.Text = glyph;
            t.FontFamily = Theme.IconFont;
            t.FontSize = size;
            t.Foreground = fg;
            t.HorizontalAlignment = HorizontalAlignment.Center;
            t.VerticalAlignment = VerticalAlignment.Center;
            return t;
        }

        public static Border IconButton(string glyph, string tip, Action click, double size)
        {
            TextBlock icon = Glyph(glyph, size * 0.5, Theme.B("7C7C86"));
            Border b = new Border();
            b.Width = size;
            b.Height = size;
            b.CornerRadius = new CornerRadius(9);
            b.Background = Brushes.Transparent;
            b.Child = icon;
            b.Cursor = System.Windows.Input.Cursors.Hand;
            b.ToolTip = tip;
            b.Margin = new Thickness(3, 0, 3, 0);
            b.MouseEnter += delegate
            {
                b.Background = Theme.HoverBg;
                icon.Foreground = Theme.B("303036");
            };
            b.MouseLeave += delegate
            {
                b.Background = Brushes.Transparent;
                icon.Foreground = Theme.B("7C7C86");
            };
            b.MouseLeftButtonDown += delegate(object s, System.Windows.Input.MouseButtonEventArgs e)
            {
                e.Handled = true;
            };
            b.MouseLeftButtonUp += delegate(object s, System.Windows.Input.MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (click != null) click();
            };
            return b;
        }
    }
}
