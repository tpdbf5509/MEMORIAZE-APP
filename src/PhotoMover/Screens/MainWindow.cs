using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PhotoMover.Core;
using PhotoMover.Windows;

namespace PhotoMover.Screens
{
    public sealed class MainWindow : Window
    {
        static readonly string[] StepNames = { "휴대폰 연결", "보관할 곳", "사진 옮기기", "완료" };

        readonly Flow flow;
        readonly Voice voice = new Voice();
        readonly Border page = new Border();
        readonly List<TightText> steps = new List<TightText>();
        Snapshot shown;
        MovingPage moving;
        bool askingToClose, pausing, closing;

        public MainWindow(Flow flow)
        {
            this.flow = flow;
            Title = "사진 옮기기";
            Background = Look.Paper;
            Width = 1100;
            Height = 720;
            MinWidth = 640;
            MinHeight = 440;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowState = WindowState.Maximized;
            // 작은 노트북에서도 큰 모니터에서도 화면에 맞춰 글자가 커집니다.
            Content = new Viewbox
            {
                Child = Frame(),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
            };

            flow.Changed += OnChangedInBackground;
            Loaded += (_, __) => StartFlow();
            Closing += OnClosing;
        }

        void StartFlow()
        {
            var worker = new Thread(flow.Run) { IsBackground = true, Name = "사진 옮기기" };
            worker.SetApartmentState(ApartmentState.MTA);
            worker.Start();
        }

        bool awake;

        void OnChangedInBackground(Snapshot s)
        {
            bool needed = s.Step == Step.Moving || s.Step == Step.Finding;
            if (awake != needed) Awake.Keep(needed);
            awake = needed;
            Dispatcher.BeginInvoke(new Action(() => Show(s)));
        }

        Grid Frame()
        {
            var rail = new DockPanel { Margin = new Thickness(44, 58, 24, 40), LastChildFill = false };
            foreach (var name in StepNames)
            {
                var step = new TightText(name, 22, Look.SoftInk) { Margin = new Thickness(0, 0, 0, 22) };
                steps.Add(step);
                DockPanel.SetDock(step, Dock.Top);
                rail.Children.Add(step);
            }
            if (voice.Available)
            {
                var label = new TightText("소리 안내 끄기", 19, Look.SoftInk);
                Button toggle = null;
                toggle = Look.Press(label, "소리 안내 켜고 끄기", () =>
                {
                    voice.Enabled = !voice.Enabled;
                    label.Text = voice.Enabled ? "소리 안내 끄기" : "소리 안내 켜기";
                });
                DockPanel.SetDock(toggle, Dock.Bottom);
                rail.Children.Add(toggle);
            }

            var grid = new Grid { Width = 1160, Height = 700, Background = Look.Paper };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.Children.Add(new Border { BorderBrush = Look.Line, BorderThickness = new Thickness(0, 0, 1, 0), Child = rail });
            page.Padding = new Thickness(60, 50, 64, 40);
            Grid.SetColumn(page, 1);
            grid.Children.Add(page);
            return grid;
        }

        void Show(Snapshot s)
        {
            var before = shown;
            shown = s;
            if (askingToClose)
            {
                // 닫을지 묻는 동안에도 옮기기는 계속됩니다. 옮기기가 끝나거나 끊기면 그 안내가 먼저입니다.
                if (s.Step == Step.Moving || s.Step == Step.Finding) return;
                askingToClose = false;
            }
            if (pausing && (s.Step == Step.Moving || s.Step == Step.Finding)) return;
            pausing = false;
            if (s.Step == Step.Moving && before?.Step == Step.Moving && moving != null)
            {
                moving.Update(s);
                return;
            }
            Draw(s);
            Speak(before, s);
        }

        void Draw(Snapshot s)
        {
            moving?.Close();
            moving = null;
            MarkStep(s.Step);
            page.Child = PageFor(s);
        }

        void MarkStep(Step step)
        {
            int current;
            switch (step)
            {
                case Step.ConnectPhone: current = 0; break;
                case Step.ChoosePlace: current = 1; break;
                case Step.Finished: current = 3; break;
                default: current = 2; break;
            }
            for (int i = 0; i < steps.Count; i++)
            {
                steps[i].Text = (i == current ? "● " : i < current ? "✓ " : "") + StepNames[i];
                steps[i].Brush = i == current ? Look.Ink : Look.SoftInk;
            }
        }

        UIElement PageFor(Snapshot s)
        {
            switch (s.Step)
            {
                case Step.ConnectPhone:
                    return Page(Connecting(s.Phone, s.Phone == PhoneState.NeedsPermission
                        ? "휴대폰에서\n'허용'을 눌러 주세요" : "휴대폰을 컴퓨터에\n연결해 주세요", Look.Ink));
                case Step.ChoosePlace: return ChoosePlace(s);
                case Step.Finding:
                    return Page(Look.Column(
                        Look.Title("휴대폰에서 사진을 찾고 있습니다"),
                        Look.Body(s.Found == 0 ? "잠시만 기다려 주세요." : $"지금까지 {s.Found:N0}개를 찾았습니다."),
                        Space(26), KeepCable()));
                case Step.Confirm:
                    return Page(Look.Column(
                            Look.Title($"{Words.Count(s.NewPhotos, s.NewVideos)}{(s.NewVideos == 0 ? "을" : "를")}\n옮길 준비가 됐습니다"),
                            Look.Body($"보관할 곳: {s.Chosen.Title}"),
                            s.AlreadyKept > 0 ? Look.Body($"전에 보관한 {s.AlreadyKept:N0}개는 건너뜁니다.") : null,
                            Space(26),
                            Look.Note("휴대폰에 있는 사진은 지워지지 않고 그대로 남습니다.")),
                        Look.MainButton("옮기기 시작", () => flow.Send(Command.Start)),
                        Look.PlainButton("보관할 곳 바꾸기", () => flow.Send(Command.Back)));
                case Step.Moving:
                    moving = new MovingPage(s);
                    return Page(moving, Look.PlainButton("잠시 멈추기", Pause));
                case Step.PhoneLost:
                    return Page(Connecting(s.Phone, s.Phone == PhoneState.NeedsPermission
                            ? "휴대폰에서 '허용'을\n다시 눌러 주세요" : "휴대폰 연결이 끊겼습니다\n선을 다시 꽂아 주세요", Look.Warning,
                            $"지금까지 옮긴 {s.Done:N0}개는 안전합니다.\n연결되면 저절로 이어서 옮깁니다."),
                        Look.PlainButton("그만하기", Pause));
                case Step.PlaceLost:
                    return Page(Look.Column(
                            Warn("보관할 곳을 찾을 수 없습니다\n외장하드를 다시 꽂아 주세요"),
                            Look.Body($"지금까지 옮긴 {s.Done:N0}개는 안전합니다."),
                            Look.Body("외장하드가 연결되면 저절로 이어서 옮깁니다.")),
                        Look.PlainButton("그만하기", Pause));
                case Step.NotEnoughSpace:
                    return Page(Look.Column(
                            Warn("보관할 곳에 자리가 모자랍니다"),
                            Look.Body($"필요한 공간은 {Words.Size(s.NeededBytes)}인데 {Words.Size(s.FreeBytes)}만 남아 있습니다."),
                            Look.Body("더 넉넉한 외장하드를 꽂고 다른 곳을 골라 주세요."),
                            s.Done > 0 ? Look.Body($"지금까지 옮긴 {s.Done:N0}개는 안전합니다.") : null),
                        Look.MainButton("다른 곳 고르기", () => flow.Send(Command.Back)),
                        Look.PlainButton("끝내기", CloseNow));
                case Step.Stopped:
                    return Page(Look.Column(
                            Look.Title("여기서 멈췄습니다"),
                            Look.Body($"지금까지 옮긴 {s.Done:N0}개는 잘 보관되어 있습니다."),
                            Look.Body("다음에 다시 열어도 남은 사진부터 이어서 옮깁니다."),
                            Space(26), Look.Note("이제 휴대폰 선을 빼셔도 됩니다.")),
                        Look.MainButton("이어서 옮기기", () => flow.Send(Command.Continue)),
                        Look.PlainButton("끝내기", CloseNow));
                case Step.Finished: return Finished(s);
                default:
                    return Page(Look.Column(
                            Warn(s.Problem),
                            Look.Body("휴대폰의 사진은 그대로 있으니 걱정하지 않으셔도 됩니다."),
                            Look.Body("다시 해 보시고, 계속 안 되면 가족에게 이 화면을 보여 주세요."),
                            Space(26), Look.Note("기록 파일: " + Log.FilePath)),
                        Look.MainButton("다시 하기", () => flow.Send(Command.Continue)),
                        Look.PlainButton("끝내기", CloseNow));
            }
        }

        UIElement ChoosePlace(Snapshot s)
        {
            var list = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
            foreach (var place in s.Places)
            {
                var row = new DockPanel { Width = 800, Height = 96, Background = Look.Sheet };
                var free = Look.Note(Words.Size(place.FreeBytes) + " 남음");
                free.VerticalAlignment = VerticalAlignment.Center;
                free.Margin = new Thickness(0, 0, 28, 0);
                DockPanel.SetDock(free, Dock.Right);
                row.Children.Add(free);
                var title = new TightText(place.Title, 28, Look.Ink, true)
                    { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(28, 0, 0, 0) };
                row.Children.Add(title);
                var button = Look.Press(new Border { BorderBrush = Look.Line, BorderThickness = new Thickness(1), Child = row },
                    place.Title, () => flow.Send(Command.ChoosePlace, place));
                button.Margin = new Thickness(0, 0, 0, 4);
                list.Children.Add(button);
            }
            bool hasExternal = s.Places.Any(p => p.IsExternal);
            return Page(Look.Column(
                Look.Title("사진을 어디에 보관할까요?"),
                Look.Body(hasExternal ? "보관할 곳을 한 번 눌러 주세요." : "외장하드에 보관하시려면 지금 꽂아 주세요. 여기에 나타납니다."),
                new ScrollViewer { Content = list, MaxHeight = 420, Focusable = false, Margin = new Thickness(-6, 0, 0, 0), VerticalScrollBarVisibility = ScrollBarVisibility.Auto }));
        }

        UIElement Finished(Snapshot s)
        {
            var open = Look.MainButton("보관한 사진 보기", () => OpenFolder(s.Folder));
            var close = Look.PlainButton("끝내기", CloseNow);

            if (s.Failures.Count > 0)
            {
                var names = s.Failures.Take(3).Select(f => (UIElement)Look.Note($"{f.Name}: {f.Reason}")).ToList();
                if (s.Failures.Count > 3) names.Add(Look.Note($"그 밖에 {s.Failures.Count - 3:N0}개"));
                return Page(Look.Column(
                        Warn($"{s.Failures.Count:N0}개를 옮기지 못했습니다"),
                        Look.Body($"나머지 {s.Done:N0}개는 잘 보관했습니다. 못 옮긴 것도 휴대폰에는 그대로 있습니다."),
                        Look.Rule(22, 16),
                        Look.Column(names.ToArray())),
                    Look.MainButton("못 옮긴 것 다시 하기", () => flow.Send(Command.Continue)),
                    Look.PlainButton("보관한 사진 보기", () => OpenFolder(s.Folder)),
                    close);
            }

            if (s.Done == 0 && s.AlreadyKept == 0)
                return Page(Look.Column(Look.Title("휴대폰에 옮길 사진이 없습니다"), Look.Body("이제 휴대폰 선을 빼셔도 됩니다.")), close);

            return Page(Look.Column(
                    Look.Title(s.Done == 0 ? "새로 옮길 사진이 없습니다\n이미 모두 보관했습니다" : $"모두 끝났습니다\n{s.Done:N0}개를 보관했습니다"),
                    Look.Body("이제 휴대폰 선을 빼셔도 됩니다."),
                    Look.Rule(22, 16),
                    Look.Note($"보관한 곳: {s.Chosen.Title} 안의 '{PhotoStore.FolderName}' 폴더"),
                    Look.Note("휴대폰에 있는 사진은 지우지 않았습니다."),
                    s.Chosen.IsExternal ? Look.Note("외장하드는 컴퓨터를 끈 다음에 빼시면 안전합니다.") : null),
                open, close);
        }

        static UIElement Connecting(PhoneState state, string title, Brush color, string extra = null)
        {
            bool cable = state == PhoneState.NeedsPermission;
            var heading = Look.Title(title);
            heading.Brush = color;
            var texts = Look.Column(
                heading,
                extra != null ? Look.Body(extra) : null,
                Look.Rule(16, 0),
                Task("1", "휴대폰과 컴퓨터를 선으로 연결합니다", !cable, cable),
                Look.Rule(0, 0),
                Task("2", "휴대폰 화면을 켜고 잠금을 풉니다", cable, false),
                Look.Rule(0, 0),
                Task("3", "휴대폰에 뜬 창에서 '허용'을 누릅니다", cable, false),
                Look.Rule(0, 14),
                cable ? Look.Note("창이 안 보이면 선을 뺐다가 다시 꽂아 주세요.")
                    : extra == null ? Look.Note("연결되면 저절로 다음 화면으로 넘어갑니다.") : null);

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.Children.Add(texts);
            var picture = cable ? PermissionPicture() : CablePicture();
            Grid.SetColumn(picture, 1);
            grid.Children.Add(picture);
            return grid;
        }

        static UIElement Task(string number, string text, bool active, bool finished)
        {
            var row = Look.Row(
                new TightText(finished ? "✓" : number, 25, Look.SoftInk) { Width = 42 },
                new TightText(text, 25, active ? Look.Ink : Look.SoftInk, active));
            row.Margin = new Thickness(0, 13, 0, 13);
            return row;
        }

        /// <summary>휴대폰과 컴퓨터를 선으로 이은 그림입니다.</summary>
        static FrameworkElement CablePicture()
        {
            var phone = Outline(104, 186, 14);
            var cable = new Border { Width = 3, Height = 62, Background = Look.Accent };
            var screen = Outline(190, 116, 8);
            var keyboard = new Border { Width = 226, Height = 12, Background = Look.Line, CornerRadius = new CornerRadius(0, 0, 8, 8) };
            var picture = Look.Column(phone, cable, screen, keyboard);
            picture.Margin = new Thickness(30, 8, 0, 0);
            return picture;
        }

        /// <summary>휴대폰에 뜨는 '허용' 창을 그림으로 보여 줍니다.</summary>
        static FrameworkElement PermissionPicture()
        {
            var allow = new Border
            {
                Background = Look.Accent,
                Padding = new Thickness(13, 3, 13, 3),
                CornerRadius = new CornerRadius(4),
                Child = new TightText("허용", 18, Brushes.White, true),
            };
            var deny = new TightText("거부", 18, Look.SoftInk) { Margin = new Thickness(6, 3, 18, 0) };
            var phone = Outline(196, 350, 22);
            phone.Child = new Border
            {
                Background = Look.Paper,
                BorderBrush = Look.Line,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Margin = new Thickness(10, 0, 10, 26),
                Padding = new Thickness(13),
                VerticalAlignment = VerticalAlignment.Bottom,
                Child = Look.Column(
                    new TightText("휴대전화 데이터에\n접근 허용", 16, Look.Ink, true, 1.3) { Margin = new Thickness(0, 0, 0, 14) },
                    Look.Row(deny, allow)),
            };
            var picture = Look.Column(phone, new Border { Width = 3, Height = 44, Background = Look.Line });
            picture.Margin = new Thickness(36, 8, 0, 0);
            return picture;
        }

        static Border Outline(double width, double height, double corner) => new Border
        {
            Width = width,
            Height = height,
            Background = Look.Sheet,
            BorderBrush = Look.SoftInk,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(corner),
        };

        internal static UIElement KeepCable() => new Border
        {
            BorderBrush = Look.Line,
            BorderThickness = new Thickness(1),
            Background = Look.Sheet,
            Padding = new Thickness(22, 12, 22, 12),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = Look.Body("끝날 때까지 휴대폰 선을 뽑지 마세요", bold: true),
        };

        static TightText Warn(string text)
        {
            var title = Look.Title(text);
            title.Brush = Look.Warning;
            return title;
        }

        static UIElement Space(double height) => new Border { Height = height };

        static UIElement Page(UIElement body, params UIElement[] buttons)
        {
            var dock = new DockPanel();
            if (buttons.Length > 0)
            {
                var row = Look.Row(buttons);
                DockPanel.SetDock(row, Dock.Bottom);
                dock.Children.Add(row);
            }
            dock.Children.Add(body);
            return dock;
        }

        void Speak(Snapshot before, Snapshot now)
        {
            if (before?.Step == now.Step && before.Phone == now.Phone) return;
            switch (now.Step)
            {
                case Step.ConnectPhone:
                    voice.Say(now.Phone == PhoneState.NeedsPermission
                        ? "휴대폰 화면을 켜고, 허용을 눌러 주세요."
                        : "휴대폰을 컴퓨터에 선으로 연결해 주세요.");
                    break;
                case Step.ChoosePlace: voice.Say("휴대폰이 연결됐습니다. 사진을 보관할 곳을 눌러 주세요."); break;
                case Step.Confirm: voice.Say("준비가 됐습니다. 옮기기 시작 버튼을 눌러 주세요."); break;
                case Step.Moving: voice.Say("사진을 옮기고 있습니다. 끝날 때까지 선을 뽑지 마세요."); break;
                case Step.PhoneLost:
                    voice.Say(now.Phone == PhoneState.NeedsPermission
                        ? "휴대폰에서 허용을 다시 눌러 주세요."
                        : "휴대폰 연결이 끊겼습니다. 선을 다시 꽂아 주세요.");
                    break;
                case Step.PlaceLost: voice.Say("외장하드 연결이 끊겼습니다. 외장하드를 다시 꽂아 주세요."); break;
                case Step.NotEnoughSpace: voice.Say("보관할 곳에 자리가 모자랍니다."); break;
                case Step.Finished:
                    voice.Say(now.Failures.Count > 0
                        ? $"{now.Failures.Count}개를 옮기지 못했습니다. 화면을 확인해 주세요."
                        : "모두 끝났습니다. 이제 휴대폰 선을 빼셔도 됩니다.");
                    break;
            }
        }

        void Pause()
        {
            pausing = true;
            page.Child = Look.Column(Look.Title("멈추고 있습니다"), Look.Body("잠시만 기다려 주세요."));
            moving?.Close();
            moving = null;
            flow.Stop();
        }

        static void OpenFolder(string folder)
        {
            try { Process.Start("explorer.exe", "\"" + folder + "\""); }
            catch (Win32Exception e) { Log.Write(e); }
        }

        void CloseNow()
        {
            closing = true;
            Close();
        }

        void OnClosing(object sender, CancelEventArgs e)
        {
            bool busy = shown != null && (shown.Step == Step.Moving || shown.Step == Step.Finding);
            if (busy && !closing)
            {
                e.Cancel = true;
                if (!askingToClose) AskToClose();
                return;
            }
            flow.Exit();
        }

        void AskToClose()
        {
            askingToClose = true;
            moving?.Close();
            moving = null;
            page.Child = Page(Look.Column(
                    Look.Title("아직 옮기는 중입니다\n그만할까요?"),
                    Look.Body("지금까지 옮긴 사진은 안전합니다. 다음에 이어서 옮길 수 있습니다.")),
                Look.MainButton("계속 옮기기", () =>
                {
                    askingToClose = false;
                    Draw(shown);
                }),
                Look.PlainButton("그만하고 닫기", CloseNow));
        }
    }

    /// <summary>옮기는 동안의 화면입니다. 얼마나 됐는지, 얼마나 남았는지, 지금 무엇을 옮기는지 보여 줍니다.</summary>
    sealed class MovingPage : Grid
    {
        const double BarWidth = 812;
        static readonly TimeSpan Quiet = TimeSpan.FromSeconds(20);

        readonly TightText percent = new TightText("0%", 104, Look.Accent, true, 1.1);
        readonly TightText count = Look.Body("", bold: true);
        readonly TightText remaining = Look.Body("");
        readonly TightText note = Look.Body("", bold: true);
        readonly Border fill = new Border { Background = Look.Accent, HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        readonly Image picture = new Image { Stretch = Stretch.UniformToFill };
        readonly DispatcherTimer watch = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        readonly Stopwatch sinceProgress = Stopwatch.StartNew();
        double lastFraction = -1;
        string lastPicture;
        bool loadingPicture;

        public MovingPage(Snapshot s)
        {
            var frame = new Border
            {
                Width = 184, Height = 184, BorderBrush = Look.Line, BorderThickness = new Thickness(1), Background = Look.Sheet,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, ClipToBounds = true, Child = picture,
            };
            var bar = new Border
            {
                Width = BarWidth, Height = 26, BorderBrush = Look.Line, BorderThickness = new Thickness(1), Background = Look.Sheet,
                HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 14, 0, 16), Child = fill,
            };
            var notice = (Border)MainWindow.KeepCable();
            notice.Child = note;
            notice.Margin = new Thickness(0, 22, 0, 0);

            Children.Add(Look.Column(Look.Title("사진을 옮기고 있습니다"), percent, bar, count, remaining, notice));
            Children.Add(frame);

            watch.Tick += (_, __) => UpdateNote();
            watch.Start();
            UpdateNote();
            Update(s);
        }

        public void Update(Snapshot s)
        {
            if (s.Fraction != lastFraction)
            {
                lastFraction = s.Fraction;
                sinceProgress.Restart();
                UpdateNote();
            }
            percent.Text = $"{Math.Floor(s.Fraction * 100)}%";
            fill.Width = (BarWidth - 2) * s.Fraction;
            count.Text = $"전체 {s.Total:N0}개 중 {s.Done:N0}개를 옮겼습니다";
            remaining.Text = Words.Remaining(s.Remaining);
            ShowPicture(s.LastSaved);
        }

        public void Close() => watch.Stop();

        void UpdateNote() => note.Text = sinceProgress.Elapsed < Quiet
            ? "끝날 때까지 휴대폰 선을 뽑지 마세요"
            : "휴대폰 대답을 기다리고 있습니다. 휴대폰 화면을 켜 주세요";

        async void ShowPicture(string path)
        {
            if (path == null || path == lastPicture || loadingPicture || MediaTypes.IsVideo(path)) return;
            loadingPicture = true;
            lastPicture = path;
            var image = await System.Threading.Tasks.Task.Run(() => LoadPicture(path));
            if (image != null) picture.Source = image;
            await System.Threading.Tasks.Task.Delay(1500); // 너무 빨리 바뀌면 어지럽습니다.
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
                image.DecodePixelWidth = 420;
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
