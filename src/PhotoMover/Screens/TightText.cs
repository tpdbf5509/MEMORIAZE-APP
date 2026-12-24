using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;

namespace PhotoMover.Screens
{
    /// <summary>자간을 줄여 그리는 글자입니다. WPF에는 자간 설정이 없어 한 글자씩 놓습니다. 줄은 띄어쓰기에서만 바꿉니다.</summary>
    public sealed class TightText : FrameworkElement
    {
        static readonly FontFamily Font = new FontFamily("Malgun Gothic, Segoe UI, Segoe UI Symbol");
        const double Tracking = -0.02;

        readonly double size, lineHeight;
        readonly Typeface typeface;
        readonly Dictionary<string, FormattedText> letters = new Dictionary<string, FormattedText>();
        List<string> lines = new List<string>();
        Brush brush;
        string text;

        public TightText(string text, double size, Brush brush, bool bold = false, double lineHeight = 1.4)
        {
            this.text = text;
            this.size = size;
            this.brush = brush;
            this.lineHeight = lineHeight;
            typeface = new Typeface(Font, FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
            HorizontalAlignment = HorizontalAlignment.Left;
        }

        public string Text
        {
            get => text;
            set
            {
                if (text == value) return;
                text = value;
                InvalidateMeasure();
                InvalidateVisual();
            }
        }

        public Brush Brush
        {
            set
            {
                brush = value;
                letters.Clear();
                InvalidateVisual();
            }
        }

        protected override Size MeasureOverride(Size available)
        {
            lines = new List<string>();
            foreach (var paragraph in text.Split('\n'))
            {
                var line = "";
                foreach (var word in paragraph.Split(' '))
                {
                    var longer = line.Length == 0 ? word : line + " " + word;
                    if (line.Length > 0 && WidthOf(longer) > available.Width)
                    {
                        lines.Add(line);
                        line = word;
                    }
                    else line = longer;
                }
                lines.Add(line);
            }
            var width = lines.Max(l => WidthOf(l));
            return new Size(Math.Min(width, available.Width), lines.Count * size * lineHeight);
        }

        protected override void OnRender(DrawingContext drawing)
        {
            double y = 0;
            foreach (var line in lines)
            {
                double x = 0;
                foreach (var letter in Split(line))
                {
                    var glyph = Letter(letter);
                    drawing.DrawText(glyph, new Point(x, y + (size * lineHeight - glyph.Height) / 2));
                    x += Advance(glyph);
                }
                y += size * lineHeight;
            }
        }

        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

        double WidthOf(string line) => Split(line).Sum(l => Advance(Letter(l)));

        double Advance(FormattedText glyph) => glyph.WidthIncludingTrailingWhitespace + size * Tracking;

        FormattedText Letter(string letter)
        {
            if (!letters.TryGetValue(letter, out var glyph))
                letters[letter] = glyph = new FormattedText(letter, CultureInfo.GetCultureInfo("ko-KR"),
                    FlowDirection.LeftToRight, typeface, size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            return glyph;
        }

        static IEnumerable<string> Split(string line)
        {
            var letters = StringInfo.GetTextElementEnumerator(line);
            while (letters.MoveNext()) yield return letters.GetTextElement();
        }

        // 화면 읽기 프로그램이 글자를 읽을 수 있게 합니다.
        sealed class Peer : FrameworkElementAutomationPeer
        {
            public Peer(TightText owner) : base(owner) { }
            protected override string GetNameCore() => ((TightText)Owner).text;
            protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;
        }
    }
}
