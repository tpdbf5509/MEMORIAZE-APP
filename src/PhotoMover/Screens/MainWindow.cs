using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PhotoMover.Core;
using PhotoMover.Windows;

namespace PhotoMover.Screens
{
    public sealed class MainWindow : Window
    {
        static readonly string[] StepNames = { "휴대폰 연결", "보관할 곳", "사진 옮기기", "완료" };

        // 이 크기를 기준으로 그린 뒤 창 크기에 맞춰 키우거나 줄입니다.
        const double DesignWidth = 1240, DesignHeight = 760;

        readonly Flow flow;
        readonly Voice voice = new Voice();
        readonly Border page = new Border { Padding = new Thickness(72, 52, 60, 40), MaxWidth = 1400, HorizontalAlignment = HorizontalAlignment.Stretch };
        readonly StackPanel stepBar = new StackPanel { Orientation = Orientation.Horizontal };
        readonly List<BitmapSource> recent = new List<BitmapSource>();
        Snapshot shown;
        MovingPage moving;
        bool askingToClose, pausing, closing;

        public MainWindow(Flow flow)
        {
            this.flow = flow;
            Title = "사진 옮기기";
            Background = Look.Paper;
            Width = 1160;
            Height = 740;
            MinWidth = 640;
            MinHeight = 440;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowState = WindowState.Maximized;

            // 작은 노트북에서도 큰 모니터에서도 화면에 맞춰 글자가 커집니다.
            var frame = Frame();
            var scale = new ScaleTransform(1, 1);
            frame.LayoutTransform = scale;
            var room = new Grid();
            room.Children.Add(frame);
            room.SizeChanged += (_, e) =>
                scale.ScaleX = scale.ScaleY = Math.Min(e.NewSize.Width / DesignWidth, e.NewSize.Height / DesignHeight);
            Content = room;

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
            var logo = Look.Row(
                Pictures.Tile(Pictures.Photo, 42, Brushes.White, Look.Accent, 12),
                new TightText("사진 옮기기", 24, Look.Ink, true) { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) });
            DockPanel.SetDock(logo, Dock.Left);

            var bar = new DockPanel { Margin = new Thickness(72, 0, 60, 0), LastChildFill = false, MaxWidth = 1400 - 132 };
            bar.Children.Add(logo);
            if (voice.Available)
            {
                var toggle = SoundToggle();
                DockPanel.SetDock(toggle, Dock.Right);
                bar.Children.Add(toggle);
            }
            DockPanel.SetDock(stepBar, Dock.Right);
            bar.Children.Add(stepBar);

            var grid = new Grid { Background = Look.Paper };
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(80) });
            grid.RowDefinitions.Add(new RowDefinition());
            grid.Children.Add(new Border { Background = Look.Sheet, BorderBrush = Look.Line, BorderThickness = new Thickness(0, 0, 0, 1), Child = bar });
            Grid.SetRow(page, 1);
            grid.Children.Add(page);
            return grid;
        }

        Button SoundToggle()
        {
            var label = new TightText("소리 켜짐", 20, Look.SoftInk) { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
            var face = Look.Card(Look.Row(Pictures.Icon(Pictures.Sound, 24, Look.SoftInk), label), 0);
            face.Padding = new Thickness(16, 0, 18, 0);
            face.Height = 46;
            face.CornerRadius = new CornerRadius(23);
            var toggle = Look.Press(face, 26, "소리 안내 켜고 끄기", () =>
            {
                voice.Enabled = !voice.Enabled;
                label.Text = voice.Enabled ? "소리 켜짐" : "소리 꺼짐";
            });
            toggle.VerticalAlignment = VerticalAlignment.Center;
            toggle.Margin = new Thickness(26, 0, 0, 0);
            return toggle;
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
            if (s.Step == Step.ConnectPhone) recent.Clear();
            MarkStep(s.Step);
            // 찾은 개수만 바뀔 때는 화면이 깜빡이지 않게 글자만 바꿉니다.
            if (s.Step == Step.Finding && foundText != null && page.Child == findingPage)
            {
                foundText.Text = FoundWords(s);
                return;
            }
            ShowPage(PageFor(s));
        }

        void ShowPage(UIElement content)
        {
            page.Child = content;
            Look.Appear(content);
        }

        int markedStep = -1;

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
            if (current == markedStep) return;
            markedStep = current;
            stepBar.Children.Clear();
            for (int i = 0; i < StepNames.Length; i++)
            {
                if (i > 0)
                    stepBar.Children.Add(new Border { Width = 26, Height = 1, Background = Look.Line, Margin = new Thickness(14, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center });
                bool active = i == current, done = i < current;
                var mark = new Border
                {
                    Width = 32, Height = 32, CornerRadius = new CornerRadius(16), VerticalAlignment = VerticalAlignment.Center,
                    Background = active ? Look.Ink : done ? Look.Tint : Look.Sheet,
                    BorderBrush = Look.Line, BorderThickness = new Thickness(active || done ? 0 : 1),
                    Child = done
                        ? (UIElement)new Border { Child = Pictures.Icon(Pictures.Check, 20, Look.Accent, 2.6) }
                        : new TightText($"{i + 1}", 18, active ? Brushes.White : Look.SoftInk, true)
                            { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                };
                if (mark.Child is Border check) check.HorizontalAlignment = HorizontalAlignment.Center;
                stepBar.Children.Add(mark);
                stepBar.Children.Add(new TightText(StepNames[i], 21, active ? Look.Ink : Look.SoftInk, active)
                    { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) });
            }
        }

        TightText foundText;
        UIElement findingPage;

        static string FoundWords(Snapshot s) => s.Found == 0 ? "잠시만 기다려 주세요" : $"지금까지 {s.Found:N0}개를 찾았습니다";

        static TightText KeepCableText() => new TightText("끝날 때까지 휴대폰 선을 뽑지 마세요", 25, Look.Ink, true);

        UIElement PageFor(Snapshot s)
        {
            switch (s.Step)
            {
                case Step.ConnectPhone: return Connecting(s, false);
                case Step.PhoneLost: return Connecting(s, true);
                case Step.ChoosePlace: return ChoosePlace(s);
                case Step.Finding:
                    foundText = Look.Body(FoundWords(s));
                    return findingPage = Page(
                        Look.Column(Look.Title("휴대폰에서 사진을\n찾고 있습니다"), foundText, MovingPage.KeepCable(KeepCableText())),
                        Look.Panel(Pictures.Searching()));
                case Step.Confirm: return Confirm(s);
                case Step.Moving:
                    moving = new MovingPage(s, recent);
                    return Page(moving.Left, moving.Right, Look.PlainButton("잠시 멈추기", Pause));
                case Step.PlaceLost:
                    return Page(
                        Look.Column(
                            Look.Badge("연결 끊김", Look.Warning, Look.WarningTint),
                            Look.Title("외장하드를\n다시 꽂아 주세요"),
                            Look.Body($"지금까지 옮긴 {s.Done:N0}개는 안전합니다."),
                            Look.Body("연결되면 저절로 이어서 옮깁니다.")),
                        Look.Panel(Pictures.Big(Pictures.Drive, Look.Warning), Look.WarningTint),
                        Look.PlainButton("그만하기", Pause));
                case Step.NotEnoughSpace: return NotEnoughSpace(s);
                case Step.Stopped:
                    return Page(
                        Look.Column(
                            Look.Title("여기서 멈췄습니다"),
                            Look.Body($"지금까지 옮긴 {s.Done:N0}개는 잘 보관되어 있습니다."),
                            Look.Body("다음에 다시 열어도 남은 사진부터 옮깁니다."),
                            Space(18),
                            Look.Note("이제 휴대폰 선을 빼셔도 됩니다.")),
                        Look.Panel(Pictures.Album(recent, Pictures.Photo)),
                        Look.MainButton("이어서 옮기기", () => flow.Send(Command.Continue)),
                        Look.PlainButton("끝내기", CloseNow));
                case Step.Finished: return Finished(s);
                default:
                    return Page(
                        Look.Column(
                            Look.Badge("문제가 생겼습니다", Look.Warning, Look.WarningTint),
                            Look.Title(s.Problem.TrimEnd('.')),
                            Look.Body("휴대폰의 사진은 그대로 있으니 걱정하지 않으셔도 됩니다. 계속 안 되면 가족에게 이 화면을 보여 주세요."),
                            Space(14),
                            Look.Note("기록 파일: " + Log.FilePath)),
                        Look.Panel(Pictures.Big(Pictures.Alert, Look.Warning), Look.WarningTint),
                        Look.MainButton("다시 하기", () => flow.Send(Command.Continue)),
                        Look.PlainButton("끝내기", CloseNow));
            }
        }

        UIElement Connecting(Snapshot s, bool lost)
        {
            bool cable = s.Phone == PhoneState.NeedsPermission;
            var title = cable ? "휴대폰에서\n'허용'을 눌러 주세요"
                : lost ? "휴대폰 선을\n다시 꽂아 주세요" : "휴대폰을 컴퓨터에\n연결해 주세요";
            var badge = lost && !cable ? Look.Badge("연결 끊김", Look.Warning, Look.WarningTint)
                : Look.Badge(cable ? "휴대폰을 찾았습니다" : "휴대폰을 기다리고 있습니다", Look.Accent, Look.Tint, pulse: true);
            var hint = lost ? $"지금까지 옮긴 {s.Done:N0}개는 안전합니다. 연결되면 저절로 이어서 옮깁니다."
                : cable ? "창이 안 보이면 선을 뺐다가 다시 꽂아 주세요." : "연결되면 저절로 다음 화면으로 넘어갑니다.";

            var tasks = Look.Column(
                Task("1", "휴대폰과 컴퓨터를 선으로 연결합니다", !cable, cable),
                Look.Rule(),
                Task("2", "휴대폰 화면을 켜고 잠금을 풉니다", cable, false),
                Look.Rule(),
                Task("3", "휴대폰에 뜬 창에서 '허용'을 누릅니다", cable, false));
            var card = Look.Card(tasks, 0);
            card.Padding = new Thickness(26, 4, 26, 4);
            card.Margin = new Thickness(0, 0, 0, 16);

            var left = Look.Column(badge, Look.Title(title), card, Look.Note(hint));
            var right = Look.Panel(cable ? Pictures.Permission() : Pictures.Cable(lost), lost && !cable ? Look.WarningTint : Look.Tint);
            return lost ? Page(left, right, Look.PlainButton("그만하기", Pause)) : Page(left, right);
        }

        static UIElement Task(string number, string text, bool active, bool finished)
        {
            UIElement mark = finished
                ? Pictures.Tile(Pictures.Check, 30, Look.Accent, Look.Tint, 15)
                : (UIElement)new TightText(number, 25, active ? Look.Accent : Look.SoftInk, true);
            var row = Look.Row(
                new Border { Width = 42, Child = mark },
                new TightText(text, 25, active ? Look.Ink : Look.SoftInk, active) { VerticalAlignment = VerticalAlignment.Center });
            row.Margin = new Thickness(0, 12, 0, 12);
            return row;
        }

        UIElement ChoosePlace(Snapshot s)
        {
            var list = new StackPanel();
            foreach (var place in s.Places) list.Children.Add(PlaceCard(place));
            if (!s.Places.Any(p => p.IsExternal)) list.Children.Add(EmptyPlace());
            return Page(Look.Column(
                Look.Title("사진을 어디에 보관할까요?"),
                Look.Body("보관할 곳을 한 번 눌러 주세요."),
                Space(22),
                new ScrollViewer
                {
                    Content = list, MaxHeight = 420, Focusable = false, Margin = new Thickness(-4, 0, 0, 0),
                    HorizontalAlignment = HorizontalAlignment.Left, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                }), null);
        }

        UIElement PlaceCard(Place place)
        {
            const double meterWidth = 560;
            double used = place.TotalBytes > 0 ? 1 - (double)place.FreeBytes / place.TotalBytes : 0;
            var meter = new Border
            {
                Width = meterWidth, Height = 8, Background = Look.Tint, CornerRadius = new CornerRadius(4),
                HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0),
                Child = new Border
                {
                    Width = meterWidth * Math.Max(0, Math.Min(1, used)), Background = Look.SoftInk, CornerRadius = new CornerRadius(4),
                    HorizontalAlignment = HorizontalAlignment.Left,
                },
            };
            var free = Look.Note(Words.Size(place.FreeBytes) + " 남음");
            free.HorizontalAlignment = HorizontalAlignment.Right;
            free.VerticalAlignment = VerticalAlignment.Center;
            var heading = new Grid { Width = meterWidth };
            heading.Children.Add(new TightText(place.Title, 27, Look.Ink, true));
            heading.Children.Add(free);

            var texts = Look.Column(heading, meter);
            texts.VerticalAlignment = VerticalAlignment.Center;
            texts.Margin = new Thickness(24, 0, 36, 0);
            var card = Look.Card(Look.Row(
                Pictures.Tile(place.IsExternal ? Pictures.Drive : Pictures.Computer, 72, Look.Accent, Look.Tint, 18),
                texts,
                Pictures.Icon(Pictures.Next, 28, Look.SoftInk)), 24);
            var button = Look.Press(card, 23, place.Title, () => flow.Send(Command.ChoosePlace, place));
            button.Margin = new Thickness(0, 0, 0, 10);
            return button;
        }

        /// <summary>외장하드를 꽂으면 카드가 나타날 자리입니다.</summary>
        static UIElement EmptyPlace()
        {
            var words = Look.Note("외장하드에 보관하시려면 지금 꽂아 주세요. 여기에 나타납니다.");
            words.VerticalAlignment = VerticalAlignment.Center;
            words.Margin = new Thickness(24, 0, 0, 0);
            var grid = new Grid { Height = 104, Margin = new Thickness(4) };
            grid.Children.Add(new System.Windows.Shapes.Rectangle
            {
                Stroke = Look.SoftInk, StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 5, 5 }, RadiusX = 20, RadiusY = 20, Opacity = 0.6,
            });
            var row = Look.Row(Pictures.Icon(Pictures.Drive, 36, Look.SoftInk), words);
            row.Margin = new Thickness(42, 0, 24, 0);
            grid.Children.Add(row);
            return grid;
        }

        UIElement Confirm(Snapshot s)
        {
            int all = s.NewPhotos + s.NewVideos;
            var rows = new List<UIElement>();
            void Add(string name, string value)
            {
                if (rows.Count > 0) rows.Add(Look.Rule(16, 16));
                rows.Add(Look.Column(Look.Note(name), new TightText(value, 28, Look.Ink, true)));
            }
            Add("옮길 것", Words.Count(s.NewPhotos, s.NewVideos));
            Add("보관할 곳", s.Chosen.Title);
            if (s.AlreadyKept > 0) Add("전에 보관해서 건너뛸 것", $"{s.AlreadyKept:N0}개");
            var card = Look.Card(Look.Column(rows.ToArray()), 32);
            card.VerticalAlignment = VerticalAlignment.Top;

            return Page(
                Look.Column(
                    Look.Title($"{all:N0}개를\n옮길 준비가 됐습니다"),
                    Look.Body("휴대폰에 있는 사진은 지워지지 않고 그대로 남습니다.")),
                card,
                Look.MainButton("옮기기 시작", () => flow.Send(Command.Start)),
                Look.PlainButton("보관할 곳 바꾸기", () => flow.Send(Command.Back)));
        }

        UIElement NotEnoughSpace(Snapshot s)
        {
            var card = Look.Card(Look.Column(
                Look.Note("필요한 공간"), new TightText(Words.Size(s.NeededBytes), 40, Look.Warning, true),
                Look.Rule(18, 18),
                Look.Note("지금 남은 공간"), new TightText(Words.Size(s.FreeBytes), 40, Look.Ink, true)), 32);
            card.VerticalAlignment = VerticalAlignment.Top;
            return Page(
                Look.Column(
                    Look.Badge("자리가 모자랍니다", Look.Warning, Look.WarningTint),
                    Look.Title("더 넉넉한 곳을\n골라 주세요"),
                    Look.Body("다른 외장하드를 꽂고 다시 고르시면 됩니다."),
                    s.Done > 0 ? Look.Body($"지금까지 옮긴 {s.Done:N0}개는 안전합니다.") : null),
                card,
                Look.MainButton("다른 곳 고르기", () => flow.Send(Command.Back)),
                Look.PlainButton("끝내기", CloseNow));
        }

        UIElement Finished(Snapshot s)
        {
            var close = Look.PlainButton("끝내기", CloseNow);

            if (s.Failures.Count > 0)
            {
                var rows = new List<UIElement>();
                foreach (var failure in s.Failures.Take(3))
                {
                    if (rows.Count > 0) rows.Add(Look.Rule(12, 12));
                    rows.Add(new TightText(failure.Name, 21, Look.Ink, true));
                    rows.Add(new TightText(failure.Reason, 20, Look.SoftInk));
                }
                if (s.Failures.Count > 3)
                {
                    rows.Add(Look.Rule(12, 12));
                    rows.Add(Look.Note($"그 밖에 {s.Failures.Count - 3:N0}개"));
                }
                var card = Look.Card(Look.Column(rows.ToArray()));
                card.VerticalAlignment = VerticalAlignment.Top;
                return Page(
                    Look.Column(
                        Look.Badge("확인이 필요합니다", Look.Warning, Look.WarningTint),
                        Look.Title($"{s.Failures.Count:N0}개를\n옮기지 못했습니다"),
                        Look.Body($"나머지 {s.Done:N0}개는 잘 보관했습니다. 못 옮긴 것도 휴대폰에는 그대로 있습니다.")),
                    card,
                    Look.MainButton("다시 하기", () => flow.Send(Command.Continue)),
                    Look.PlainButton("사진 보기", () => OpenFolder(s.Folder)),
                    close);
            }

            if (s.Done == 0 && s.AlreadyKept == 0)
                return Page(
                    Look.Column(Look.Title("휴대폰에\n옮길 사진이 없습니다"), Look.Body("이제 휴대폰 선을 빼셔도 됩니다.")),
                    Look.Panel(Pictures.Big(Pictures.Photo, Look.Accent)), close);

            return Page(
                Look.Column(
                    Look.Badge("모두 끝났습니다", Look.Accent, Look.Tint),
                    Look.Title(s.Done == 0 ? "이미 모두\n보관되어 있습니다" : $"{s.Done:N0}개를\n안전하게 보관했습니다"),
                    Look.Body("이제 휴대폰 선을 빼셔도 됩니다.", bold: true),
                    Look.Rule(22, 18),
                    Look.Note($"{s.Chosen.Title}의 '{PhotoStore.FolderName}' 폴더에 있습니다."),
                    Look.Note("휴대폰에 있는 사진은 지우지 않았습니다."),
                    s.Chosen.IsExternal ? Look.Note("외장하드는 컴퓨터를 끈 다음에 빼시면 안전합니다.") : null),
                Look.Panel(Pictures.Album(recent, Pictures.Check)),
                Look.MainButton("보관한 사진 보기", () => OpenFolder(s.Folder)), close);
        }

        static UIElement Space(double height) => new Border { Height = height };

        /// <summary>왼쪽에 글과 버튼, 오른쪽에 그림이나 카드를 놓습니다.</summary>
        static UIElement Page(UIElement left, UIElement right, params UIElement[] buttons)
        {
            var dock = new DockPanel();
            if (buttons.Length > 0)
            {
                var row = Look.Row(buttons);
                DockPanel.SetDock(row, Dock.Bottom);
                dock.Children.Add(row);
            }
            dock.Children.Add(left);
            if (right == null) return dock;

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(440) });
            grid.Children.Add(dock);
            Grid.SetColumn(right, 2);
            grid.Children.Add(right);
            return grid;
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
            ShowPage(Look.Column(Look.Title("멈추고 있습니다"), Look.Body("잠시만 기다려 주세요.")));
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
            ShowPage(Page(
                Look.Column(
                    Look.Title("아직 옮기는 중입니다\n그만할까요?"),
                    Look.Body("지금까지 옮긴 사진은 안전합니다. 다음에 이어서 옮길 수 있습니다.")),
                Look.Panel(Pictures.Album(recent, Pictures.Photo)),
                Look.MainButton("계속 옮기기", () =>
                {
                    askingToClose = false;
                    Draw(shown);
                }),
                Look.PlainButton("그만하고 닫기", CloseNow)));
        }
    }
}
