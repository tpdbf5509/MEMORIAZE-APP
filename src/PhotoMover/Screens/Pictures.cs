using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace PhotoMover.Screens
{
    /// <summary>선으로 그린 아이콘과 안내 그림입니다.</summary>
    static class Pictures
    {
        // 24 x 24 칸에 그린 아이콘입니다.
        public const string Photo = "M4,5 H20 A1,1 0 0 1 21,6 V18 A1,1 0 0 1 20,19 H4 A1,1 0 0 1 3,18 V6 A1,1 0 0 1 4,5 Z M3.5,16.5 L9,11 L13,15 L16,12.5 L20.5,16.5 M15.5,8.7 A0.7,0.7 0 1 0 15.51,8.7";
        public const string Drive = "M6,3 H18 A2,2 0 0 1 20,5 V19 A2,2 0 0 1 18,21 H6 A2,2 0 0 1 4,19 V5 A2,2 0 0 1 6,3 Z M4,15 H20 M15.5,18 H16.5 M7.5,18 H11";
        public const string Computer = "M5,5 H19 A1,1 0 0 1 20,6 V15 H4 V6 A1,1 0 0 1 5,5 Z M2,18 H22";
        public const string Check = "M5,12.5 L10,17.5 L19,7";
        public const string Next = "M9,5 L16,12 L9,19";
        public const string Alert = "M12,6 V13.5 M12,17.4 V17.6";
        public const string Sound = "M4,9.5 V14.5 H7.5 L12,18.5 V5.5 L7.5,9.5 Z M15.5,9 A4.5,4.5 0 0 1 15.5,15 M18,6.5 A8,8 0 0 1 18,17.5";

        public static Path Icon(string shape, double size, Brush brush, double thickness = 1.6) => new Path
        {
            Data = Geometry.Parse(shape),
            Stroke = brush,
            StrokeThickness = thickness,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            LayoutTransform = new ScaleTransform(size / 24, size / 24),
            Width = 24,
            Height = 24,
            VerticalAlignment = VerticalAlignment.Center,
        };

        /// <summary>둥근 바탕 위의 아이콘입니다.</summary>
        public static Border Tile(string shape, double size, Brush brush, Brush background, double corner) => new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(corner),
            Background = background,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Child = Center(Icon(shape, size * 0.56, brush)),
        };

        static T Center<T>(T element) where T : FrameworkElement
        {
            element.HorizontalAlignment = HorizontalAlignment.Center;
            element.VerticalAlignment = VerticalAlignment.Center;
            return element;
        }

        static T At<T>(T element, double x, double y) where T : UIElement
        {
            Canvas.SetLeft(element, x);
            Canvas.SetTop(element, y);
            return element;
        }

        /// <summary>휴대폰과 컴퓨터를 선으로 이은 그림입니다.</summary>
        public static UIElement Cable(bool broken)
        {
            var canvas = Center(new Canvas { Width = 440, Height = 470 });
            var color = broken ? Look.Warning : Look.Accent;

            var cable = new Path
            {
                Data = Geometry.Parse(broken
                    ? "M125,342 V372 C125,388 130,398 140,406 M197,416 H206"
                    : "M125,342 V376 C125,404 142,416 170,416 H206"),
                Stroke = color,
                StrokeThickness = 4,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
            };
            canvas.Children.Add(cable);
            if (broken)
                canvas.Children.Add(At(Tile("M7,7 L17,17 M17,7 L7,17", 46, Look.Warning, Look.Sheet, 23), 148, 393));
            else
                Look.Pulse(cable, 0.35);

            canvas.Children.Add(At(Phone(154, 280, null), 48, 62));

            var screen = new Border
            {
                Width = 184, Height = 122, Background = Look.Sheet, BorderBrush = Look.SoftInk, BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(12, 12, 0, 0), Child = Center(Icon(Photo, 50, Look.SoftInk, 1.1)),
            };
            canvas.Children.Add(At(screen, 218, 286));
            canvas.Children.Add(At(new Border
            {
                Width = 212, Height = 15, Background = Look.Sheet, BorderBrush = Look.SoftInk, BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(0, 0, 10, 10),
            }, 204, 408));
            return canvas;
        }

        /// <summary>휴대폰에 뜨는 '허용' 창을 보여 줍니다.</summary>
        public static UIElement Permission()
        {
            var ring = new Border { BorderBrush = Look.Accent, BorderThickness = new Thickness(3), CornerRadius = new CornerRadius(14), Margin = new Thickness(-7) };
            Look.Pulse(ring, 0);
            var allow = new Grid();
            allow.Children.Add(new Border
            {
                Background = Look.Accent, CornerRadius = new CornerRadius(9), Padding = new Thickness(22, 6, 22, 6),
                Child = new TightText("허용", 20, Brushes.White, true),
            });
            allow.Children.Add(ring);
            DockPanel.SetDock(allow, Dock.Right);
            var buttons = new DockPanel { LastChildFill = false };
            buttons.Children.Add(allow);
            buttons.Children.Add(new TightText("거부", 20, Look.SoftInk) { Margin = new Thickness(12, 5, 0, 0) });

            var dialog = Look.Card(Look.Column(
                new TightText("휴대전화 데이터에\n접근 허용", 19, Look.Ink, true, 1.35) { Margin = new Thickness(0, 0, 0, 20) },
                buttons), 18);
            dialog.VerticalAlignment = VerticalAlignment.Bottom;
            dialog.Margin = new Thickness(12, 0, 12, 18);
            return Center(Phone(244, 410, dialog));
        }

        static Border Phone(double width, double height, UIElement over)
        {
            const int columns = 3;
            var gallery = new Canvas { Opacity = over == null ? 1 : 0.45 };
            double gap = 5, edge = 10, top = width * 0.2;
            double tile = (width - 3 - edge * 2 - gap * (columns - 1)) / columns;
            int color = 0;
            for (double y = top; y + tile < height - 12; y += tile + gap)
                for (int x = 0; x < columns; x++, color += 1)
                    gallery.Children.Add(At(new Border
                    {
                        Width = tile, Height = tile, CornerRadius = new CornerRadius(5),
                        Background = Look.Pastels[(color + color / columns) % Look.Pastels.Length],
                    }, edge + x * (tile + gap), y));
            gallery.Children.Add(At(new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(5), Background = Look.SoftInk }, width / 2 - 6, width * 0.07));

            var inside = new Grid();
            inside.Children.Add(gallery);
            if (over != null) inside.Children.Add(over);
            return new Border
            {
                Width = width, Height = height, Background = Look.Sheet, BorderBrush = Look.SoftInk, BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(width * 0.13), Child = inside,
            };
        }

        /// <summary>사진을 찾는 동안 사진 자리가 하나씩 밝아집니다.</summary>
        public static UIElement Searching()
        {
            var grid = Center(new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Width = 366, Height = 366 });
            for (int i = 0; i < 9; i++)
            {
                var tile = new Border { CornerRadius = new CornerRadius(14), Margin = new Thickness(6), Background = Look.Pastels[(i * 5 + i / 3) % Look.Pastels.Length] };
                if (SystemParameters.ClientAreaAnimation)
                    tile.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, 0.25, new Duration(TimeSpan.FromMilliseconds(700)))
                    {
                        AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
                        BeginTime = TimeSpan.FromMilliseconds((i % 3 + i / 3) * 160),
                    });
                grid.Children.Add(tile);
            }
            return grid;
        }

        /// <summary>방금 보관한 사진들을 보여 줍니다. 아직 없으면 아이콘을 보여 줍니다.</summary>
        public static UIElement Album(IReadOnlyList<BitmapSource> photos, string emptyIcon)
        {
            if (photos.Count == 0) return Big(emptyIcon, Look.Accent);
            int side = photos.Count >= 4 ? 2 : 1;
            var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = side, Rows = side, Margin = new Thickness(18) };
            for (int i = 0; i < side * side; i++)
                grid.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(16), Margin = new Thickness(6),
                    Background = Fill(photos[photos.Count - 1 - i]),
                });
            return grid;
        }

        public static UIElement Big(string icon, Brush brush) => Center(Tile(icon, 190, brush, Look.Sheet, 48));

        public static Brush Fill(BitmapSource photo) => new ImageBrush(photo) { Stretch = Stretch.UniformToFill };
    }
}
