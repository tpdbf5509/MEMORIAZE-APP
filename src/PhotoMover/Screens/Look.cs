using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace PhotoMover.Screens
{
    /// <summary>색과 버튼 모양을 한곳에 모았습니다.</summary>
    static class Look
    {
        public static readonly Brush Paper = Color(0xF4, 0xF1, 0xEA);
        public static readonly Brush Sheet = Color(0xFB, 0xF9, 0xF5);
        public static readonly Brush Line = Color(0xD3, 0xCD, 0xC1);
        public static readonly Brush Ink = Color(0x36, 0x3F, 0x45);
        public static readonly Brush SoftInk = Color(0x60, 0x68, 0x6C);
        public static readonly Brush Accent = Color(0x4C, 0x75, 0x73);
        public static readonly Brush Warning = Color(0x9A, 0x58, 0x45);

        static Brush Color(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        public static TightText Title(string text) =>
            new TightText(text, 46, Ink, bold: true, lineHeight: 1.22) { Margin = new Thickness(0, 0, 0, 18) };

        public static TightText Body(string text, bool bold = false) =>
            new TightText(text, 25, Ink, bold, 1.45);

        public static TightText Note(string text) => new TightText(text, 21, SoftInk);

        public static Border Rule(double top, double bottom) =>
            new Border { Height = 1, Background = Line, Margin = new Thickness(0, top, 0, bottom) };

        public static Button MainButton(string text, Action click)
        {
            var button = Press(new Border
            {
                Background = Accent,
                Padding = new Thickness(44, 0, 44, 0),
                Height = 84,
                Child = new TightText(text, 30, Brushes.White, true) { VerticalAlignment = VerticalAlignment.Center },
            }, text, click);
            button.IsDefault = true;
            return button;
        }

        public static Button PlainButton(string text, Action click) => Press(new Border
        {
            Background = Sheet,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(36, 0, 36, 0),
            Height = 84,
            Child = new TightText(text, 27, Ink) { VerticalAlignment = VerticalAlignment.Center },
        }, text, click);

        /// <summary>안쪽 모양만 보이는 버튼입니다. 마우스를 올리거나 키보드로 고르면 테두리가 진해집니다.</summary>
        public static Button Press(UIElement face, string name, Action click)
        {
            var frame = new FrameworkElementFactory(typeof(Border));
            frame.SetValue(Border.BorderThicknessProperty, new Thickness(3));
            frame.SetValue(Border.PaddingProperty, new Thickness(3));
            frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(3));
            frame.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            frame.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush")
            {
                RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent),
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
                Margin = new Thickness(-6, 0, 14, 0),
            };
            void Outline() => button.BorderBrush = button.IsMouseOver || button.IsKeyboardFocused ? SoftInk : Brushes.Transparent;
            button.MouseEnter += (_, __) => Outline();
            button.MouseLeave += (_, __) => Outline();
            button.GotKeyboardFocus += (_, __) => Outline();
            button.LostKeyboardFocus += (_, __) => Outline();
            button.Click += (_, __) => click();
            AutomationProperties.SetName(button, name);
            return button;
        }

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
