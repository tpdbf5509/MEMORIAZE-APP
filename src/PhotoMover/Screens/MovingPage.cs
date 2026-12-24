using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PhotoMover.Core;

namespace PhotoMover.Screens
{
    /// <summary>옮기는 동안의 화면입니다. 얼마나 됐는지, 얼마나 남았는지, 지금 무엇을 옮기는지 보여 줍니다.</summary>
    sealed class MovingPage
    {
        static readonly TimeSpan Quiet = TimeSpan.FromSeconds(20);

        readonly TightText percent = new TightText("0%", 116, Look.Accent, true, 1.05) { Margin = new Thickness(-4, 0, 0, 0) };
        readonly TightText count = Look.Body("", bold: true);
        readonly TightText remaining = Look.Body("");
        readonly TightText note = new TightText("", 25, Look.Ink, true) { VerticalAlignment = VerticalAlignment.Center };
        readonly Border fill = new Border { Background = Look.Accent, CornerRadius = new CornerRadius(9), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        readonly Border track;
        readonly Border before = Frame(), now = Frame();
        readonly DispatcherTimer watch = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        readonly Stopwatch sinceProgress = Stopwatch.StartNew();
        readonly List<BitmapSource> recent;
        double fraction = -1;
        string lastPicture;
        bool loadingPicture;

        public UIElement Left { get; }
        public UIElement Right { get; }

        /// <param name="recent">방금 옮긴 사진 네 장까지를 여기에 모아 완료 화면에서 다시 보여 줍니다.</param>
        public MovingPage(Snapshot s, List<BitmapSource> recent)
        {
            this.recent = recent;
            track = new Border
            {
                Height = 18, Background = Look.Line, CornerRadius = new CornerRadius(9),
                Margin = new Thickness(0, 12, 0, 20), Child = fill,
            };
            track.SizeChanged += (_, __) => FillTo(fraction);

            Left = Look.Column(
                Look.Title("사진을 옮기고 있습니다"), percent, track, count, remaining, KeepCable(note));

            var pictures = new Grid();
            pictures.Children.Add(Pictures.Big(Pictures.Photo, Look.Accent));
            pictures.Children.Add(before);
            pictures.Children.Add(now);
            var label = new Border
            {
                Background = Look.Sheet, CornerRadius = new CornerRadius(18), Padding = new Thickness(16, 4, 16, 4),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(20),
                Child = new TightText("방금 옮긴 사진", 20, Look.Ink),
            };
            pictures.Children.Add(label);
            Right = Look.Panel(pictures);
            if (recent.Count > 0) now.Background = Pictures.Fill(recent[recent.Count - 1]);

            watch.Tick += (_, __) => UpdateNote();
            watch.Start();
            UpdateNote();
            Update(s);
        }

        static Border Frame() => new Border { CornerRadius = new CornerRadius(28) };

        public static Border KeepCable(TightText text) => new Border
        {
            Background = Look.Tint,
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(20, 14, 26, 14),
            Margin = new Thickness(0, 26, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = text,
        };

        public void Update(Snapshot s)
        {
            if (s.Fraction != fraction)
            {
                fraction = s.Fraction;
                sinceProgress.Restart();
                UpdateNote();
                FillTo(fraction);
            }
            percent.Text = $"{Math.Floor(s.Fraction * 100)}%";
            count.Text = $"전체 {s.Total:N0}개 중 {s.Done:N0}개를 옮겼습니다";
            remaining.Text = Words.Remaining(s.Remaining);
            ShowPicture(s.LastSaved);
        }

        public void Close() => watch.Stop();

        void FillTo(double part)
        {
            if (track.ActualWidth > 0) Look.Widen(fill, track.ActualWidth * Math.Max(0, part));
        }

        void UpdateNote() => note.Text = sinceProgress.Elapsed < Quiet
            ? "끝날 때까지 휴대폰 선을 뽑지 마세요"
            : "휴대폰 화면을 켜 주세요. 대답을 기다리고 있습니다";

        async void ShowPicture(string path)
        {
            if (path == null || path == lastPicture || loadingPicture || MediaTypes.IsVideo(path)) return;
            loadingPicture = true;
            lastPicture = path;
            var image = await Task.Run(() => LoadPicture(path));
            if (image != null)
            {
                before.Background = now.Background;
                now.Background = Pictures.Fill(image);
                Look.Appear(now, 0, 400);
                recent.Add(image);
                if (recent.Count > 4) recent.RemoveAt(0);
            }
            await Task.Delay(1800); // 너무 빨리 바뀌면 어지럽습니다.
            loadingPicture = false;
        }

        static BitmapSource LoadPicture(string path)
        {
            try
            {
                var bytes = File.ReadAllBytes(path);
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.DecodePixelWidth = 900;
                image.StreamSource = new MemoryStream(bytes);
                image.EndInit();

                var details = BitmapFrame.Create(new MemoryStream(bytes), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Metadata as BitmapMetadata;
                var turned = new TransformedBitmap(image, new RotateTransform(Angle(details)));
                turned.Freeze();
                return turned;
            }
            catch (Exception)
            {
                return null; // 미리보기를 못 그리는 형식입니다. 보관에는 영향이 없습니다.
            }
        }

        static double Angle(BitmapMetadata details)
        {
            const string orientation = "/app1/ifd/{ushort=274}";
            if (details == null || !details.ContainsQuery(orientation)) return 0;
            switch (details.GetQuery(orientation))
            {
                case (ushort)3: return 180;
                case (ushort)6: return 90;
                case (ushort)8: return 270;
                default: return 0;
            }
        }
    }
}
