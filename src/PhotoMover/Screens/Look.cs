using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace PhotoMover.Screens
{
    /// <summary>색, 글자, 버튼, 카드, 움직임을 한곳에 모았습니다.</summary>
    static class Look
    {
        public static readonly Color AccentColor = Rgb(0x4C7573), AccentDark = Rgb(0x3F6462);

        public static readonly Brush Paper = Solid(0xF6F4EF);
        public static readonly Brush Sheet = Solid(0xFFFEFC);
        public static readonly Brush Line = Solid(0xDFDAD0);
        public static readonly Brush Ink = Solid(0x2F383C);
        public static readonly Brush SoftInk = Solid(0x626B70);
        public static readonly Brush Accent = Solid(0x4C7573);
        public static readonly Brush Tint = Solid(0xE7EDE9);
        public static readonly Brush Warning = Solid(0x9A5845);
        public static readonly Brush WarningTint = Solid(0xF3E8E2);

        /// <summary>사진이 놓일 자리에 쓰는 파스텔 색입니다.</summary>
        public static readonly Brush[] Pastels =
            new[] { 0xC9D8D0, 0xE6D9C4, 0xCFD3DF, 0xE3CEC4, 0xD5DFE3, 0xDAD8C6 }.Select(Solid).ToArray();

        static Color Rgb(int value) => Color.FromRgb((byte)(value >> 16), (byte)(value >> 8), (byte)value);

        static Brush Solid(int value)
        {
            var brush = new SolidColorBrush(Rgb(value));
            brush.Freeze();
            return brush;
        }

        // 글자

        public static TightText Title(string text, Brush brush = null) =>
            new TightText(text, 50, brush ?? Ink, bold: true, lineHeight: 1.2) { Margin = new Thickness(0, 0, 0, 20) };

        public static TightText Body(string text, bool bold = false) => new TightText(text, 27, bold ? Ink : SoftInk, bold, 1.5);

        public static TightText Note(string text) => new TightText(text, 22, SoftInk, lineHeight: 1.5);

        // 상자

        public static Border Card(UIElement child, double padding = 28) => new Border
        {
            Background = Sheet,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(20),
            Padding = new Thickness(padding),
            Child = child,
        };

        /// <summary>그림이 들어가는 오른쪽 판입니다.</summary>
        public static Border Panel(UIElement child, Brush background = null) => new Border
        {
            Background = background ?? Tint,
            CornerRadius = new CornerRadius(28),
            Height = 470,
            VerticalAlignment = VerticalAlignment.Top,
            Child = child,
        };

        /// <summary>작은 상태 표시입니다.</summary>
        public static Border Badge(string text, Brush color, Brush background, bool pulse = false)
        {
            var dot = new Border
            {
                Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = color,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0),
            };
            if (pulse) Pulse(dot);
            return new Border
            {
                Background = background,
                CornerRadius = new CornerRadius(20),
                Padding = new Thickness(16, 5, 18, 5),
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 0, 0, 22),
                Child = Row(dot, new TightText(text, 21, color, true)),
            };
        }

        public static Border Rule(double top = 0, double bottom = 0) =>
            new Border { Height = 1, Background = Line, Margin = new Thickness(0, top, 0, bottom) };

        // 버튼

        public static Button MainButton(string text, Action click)
        {
            var background = new SolidColorBrush(AccentColor);
            var button = Press(new Border
            {
                Background = background,
                CornerRadius = new CornerRadius(16),
                Padding = new Thickness(40, 0, 40, 0),
                Height = 80,
                Child = new TightText(text, 29, Brushes.White, true) { VerticalAlignment = VerticalAlignment.Center },
            }, 19, text, click);
            button.MouseEnter += (_, __) => Fade(background, AccentDark);
            button.MouseLeave += (_, __) => Fade(background, AccentColor);
            button.IsDefault = true;
            return button;
        }

        public static Button PlainButton(string text, Action click)
        {
            var face = Card(new TightText(text, 27, Ink) { VerticalAlignment = VerticalAlignment.Center });
            face.CornerRadius = new CornerRadius(16);
            face.Padding = new Thickness(32, 0, 32, 0);
            face.Height = 80;
            return Press(face, 19, text, click);
        }

        /// <summary>안쪽 모양만 보이는 버튼입니다. 마우스를 올리거나 키보드로 고르면 바깥 테두리가 나타납니다.</summary>
        public static Button Press(UIElement face, double corner, string name, Action click)
        {
            var frame = new FrameworkElementFactory(typeof(Border));
            frame.SetValue(Border.BorderThicknessProperty, new Thickness(2));
            frame.SetValue(Border.PaddingProperty, new Thickness(2));
            frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(corner));
            frame.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            frame.SetBinding(Border.BorderBrushProperty, new Binding("BorderBrush")
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent),
            });
            frame.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));

            var button = new Button
            {
                Template = new ControlTemplate(typeof(Button)) { VisualTree = frame },
                Content = face,
                BorderBrush = Brushes.Transparent,
                Cursor = Cursors.Hand,
                FocusVisualStyle = null,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(-4, 0, 14, 0),
            };
            void Outline() => button.BorderBrush = button.IsMouseOver || button.IsKeyboardFocused ? Accent : Brushes.Transparent;
            button.MouseEnter += (_, __) => Outline();
            button.MouseLeave += (_, __) => Outline();
            button.GotKeyboardFocus += (_, __) => Outline();
            button.LostKeyboardFocus += (_, __) => Outline();
            button.Click += (_, __) => click();
            AutomationProperties.SetName(button, name);
            return button;
        }

        // 움직임. 윈도우에서 애니메이션을 끈 분께는 움직이지 않습니다.

        static readonly IEasingFunction Ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        static bool Moves => SystemParameters.ClientAreaAnimation;

        static void Fade(SolidColorBrush brush, Color to) =>
            brush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(to, Time(120)));

        /// <summary>새 화면이 살짝 떠오르며 나타납니다.</summary>
        public static void Appear(UIElement element, double rise = 14, int milliseconds = 260)
        {
            if (!Moves) return;
            var shift = new TranslateTransform();
            element.RenderTransform = shift;
            element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, Time(milliseconds)) { EasingFunction = Ease });
            shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(rise, 0, Time(milliseconds)) { EasingFunction = Ease });
        }

        public static void Pulse(UIElement element, double low = 0.3)
        {
            if (!Moves) return;
            element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, low, Time(850))
            {
                AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase(),
            });
        }

        public static void Widen(FrameworkElement element, double to)
        {
            if (Moves) element.BeginAnimation(FrameworkElement.WidthProperty, new DoubleAnimation(to, Time(300)));
            else element.Width = to;
        }

        static Duration Time(int milliseconds) => new Duration(TimeSpan.FromMilliseconds(milliseconds));

        // 배치

        public static StackPanel Row(params UIElement[] children) => Fill(Orientation.Horizontal, children);

        public static StackPanel Column(params UIElement[] children) => Fill(Orientation.Vertical, children);

        static StackPanel Fill(Orientation orientation, UIElement[] children)
        {
            var panel = new StackPanel { Orientation = orientation };
            foreach (var child in children)
                if (child != null) panel.Children.Add(child);
            return panel;
        }
    }
}
