using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace PhotoMover.Core
{
    public enum Step
    {
        ConnectPhone, ChoosePlace, Finding, Confirm, Moving,
        PhoneLost, PlaceLost, NotEnoughSpace, Stopped, Finished, Problem,
    }

    public enum Command { ChoosePlace, Start, Back, Continue }

    /// <summary>사진을 보관할 수 있는 곳입니다.</summary>
    public sealed class Place
    {
        public string Title;
        public string Root;
        public long FreeBytes;
        public long TotalBytes;
        public bool IsExternal;
        /// <summary>FAT32로 된 외장하드에는 4GB가 넘는 파일을 넣을 수 없습니다.</summary>
        public bool HasFourGigabyteLimit;
    }

    public interface IPlaces
    {
        List<Place> List();
        long FreeBytes(string root);
    }

    public sealed class Failure
    {
        public string Name;
        public string Reason;
    }

    /// <summary>화면이 그릴 내용을 담은 한 순간의 상태입니다. 만든 뒤에는 바꾸지 않습니다.</summary>
    public sealed class Snapshot
    {
        public Step Step;
        public PhoneState Phone;
        public IReadOnlyList<Place> Places = new Place[0];
        public Place Chosen;
        public string Folder;
        public int Found;
        public int NewPhotos, NewVideos, AlreadyKept;
        public int Total, Done;
        public double Fraction;
        public TimeSpan? Remaining;
        public string LastSaved;
        public long NeededBytes, FreeBytes;
        public IReadOnlyList<Failure> Failures = new Failure[0];
        public string Problem;
    }

    /// <summary>
    /// 연결 → 보관할 곳 → 찾기 → 옮기기 → 완료의 순서를 맡습니다.
    /// 휴대폰은 한 스레드에서만 다뤄야 하므로 Run 안에서 모두 처리합니다.
    /// </summary>
    public sealed class Flow
    {
        const long SpareBytes = 200L * 1024 * 1024;
        const long FourGigabytes = 4L * 1024 * 1024 * 1024;

        readonly IPhone phone;
        readonly IPlaces places;
        readonly int pollMs;
        readonly BlockingCollection<(Command command, Place place)> commands = new BlockingCollection<(Command, Place)>();
        readonly CancellationTokenSource exit = new CancellationTokenSource();
        volatile CancellationTokenSource stop = new CancellationTokenSource();

        Place chosen;
        PhotoStore store;
        List<PhonePhoto> todo;
        int alreadyKept, done, total;
        long doneBytes, totalBytes;
        string lastSaved;
        bool started;
        readonly List<Failure> failures = new List<Failure>();

        public event Action<Snapshot> Changed = delegate { };
        public event Action<Exception> Logged = delegate { };

        public Flow(IPhone phone, IPlaces places, int pollMs = 1500)
        {
            this.phone = phone;
            this.places = places;
            this.pollMs = pollMs;
        }

        public void Send(Command command, Place place = null) => commands.Add((command, place));

        /// <summary>지금 하던 사진까지만 정리하고 멈춥니다.</summary>
        public void Stop() => stop.Cancel();

        public void Exit()
        {
            exit.Cancel();
            stop.Cancel();
        }

        public void Run()
        {
            var next = Step.ConnectPhone;
            while (!exit.IsCancellationRequested)
            {
                try
                {
                    next = RunStep(next);
                }
                catch (OperationCanceledException)
                {
                    if (exit.IsCancellationRequested) return;
                    next = Step.Stopped;
                }
                catch (StoreWriteException e)
                {
                    Logged(e);
                    next = PlaceExists() ? Trouble("보관할 곳에 사진을 저장하지 못했습니다.") : Step.PlaceLost;
                }
                catch (Exception e)
                {
                    Logged(e);
                    // 휴대폰 선이 빠지면 여러 종류의 오류가 나므로 연결부터 다시 확인합니다.
                    next = IsPhoneReady() ? Trouble("예상하지 못한 문제가 생겼습니다.")
                        : store == null ? Step.ConnectPhone : Step.PhoneLost;
                }
            }
        }

        Step RunStep(Step step)
        {
            switch (step)
            {
                case Step.ConnectPhone: return ConnectPhone();
                case Step.ChoosePlace: return ChoosePlace();
                case Step.Finding: return FindPhotos();
                case Step.Confirm: return Confirm();
                case Step.Moving: return Move();
                case Step.PhoneLost: return WaitForPhone();
                case Step.PlaceLost: return WaitForPlace();
                default: return Ask(step);
            }
        }

        Step ConnectPhone()
        {
            StartOver();
            PhoneState? shown = null;
            while (true)
            {
                var state = SafeCheck();
                if (state == PhoneState.Ready) return Step.ChoosePlace;
                if (state != shown) Show(Step.ConnectPhone, s => s.Phone = state);
                shown = state;
                Pause();
            }
        }

        Step ChoosePlace()
        {
            StartOver();
            string shown = null;
            while (true)
            {
                if (!IsPhoneReady()) return Step.ConnectPhone;
                var list = places.List();
                var signature = string.Join("|", list.Select(p => p.Root + p.Title + p.FreeBytes / 1000000000));
                if (signature != shown) Show(Step.ChoosePlace, s => s.Places = list);
                shown = signature;

                if (!commands.TryTake(out var message, pollMs, exit.Token)) continue;
                if (message.command != Command.ChoosePlace) continue;
                chosen = message.place;
                store = new PhotoStore(chosen.Root);
                return Step.Finding;
            }
        }

        /// <summary>끊겼다가 다시 이어질 때도 여기부터 합니다. 이미 보관한 사진은 알아서 빠집니다.</summary>
        Step FindPhotos()
        {
            Show(Step.Finding);
            store.Prepare();

            var clock = Stopwatch.StartNew();
            var all = phone.FindPhotos(count =>
            {
                if (clock.ElapsedMilliseconds < 250) return;
                clock.Restart();
                Show(Step.Finding, s => s.Found = count);
            }, stop.Token);

            // 찾는 도중에 선이 빠지면 일부만 찾고 끝날 수 있습니다. 그대로 '완료'라고 하면 안 됩니다.
            if (!IsPhoneReady()) return Step.PhoneLost;

            todo = all.Where(p => !store.Has(p)).OrderBy(p => p.Modified ?? DateTime.MinValue).ToList();
            failures.Clear();
            if (!started) alreadyKept = all.Count - todo.Count;
            total = done + todo.Count;
            totalBytes = doneBytes + todo.Sum(p => p.Size);

            if (todo.Count == 0) return Step.Finished;

            long needed = todo.Sum(p => p.Size) + SpareBytes;
            long free = places.FreeBytes(chosen.Root);
            if (free < needed) return ShowSpace(needed, free);
            return started ? Step.Moving : Step.Confirm;
        }

        Step Confirm()
        {
            Show(Step.Confirm, s =>
            {
                s.NewVideos = todo.Count(p => p.IsVideo);
                s.NewPhotos = todo.Count - s.NewVideos;
            });
            while (true)
            {
                var message = commands.Take(exit.Token);
                if (message.command == Command.Start)
                {
                    NewStop();
                    return Step.Moving;
                }
                if (message.command == Command.Back) return Step.ChoosePlace;
            }
        }

        Step Move()
        {
            started = true;
            var speed = new Speed();
            var refresh = Stopwatch.StartNew();
            ShowMoving(speed, 0);

            foreach (var photo in todo)
            {
                stop.Token.ThrowIfCancellationRequested();
                long current = 0;
                for (int attempt = 1; ; attempt++)
                {
                    current = 0;
                    try
                    {
                        if (chosen.HasFourGigabyteLimit && photo.Size >= FourGigabytes)
                        {
                            failures.Add(new Failure { Name = photo.Name, Reason = "너무 큰 동영상이라 이 외장하드에는 들어가지 않습니다." });
                            break;
                        }
                        lastSaved = store.Save(photo, bytes =>
                        {
                            current += bytes;
                            speed.Add(bytes);
                            if (refresh.ElapsedMilliseconds < 200) return;
                            refresh.Restart();
                            ShowMoving(speed, current);
                        }, stop.Token);
                        done++;
                        doneBytes += photo.Size;
                        break;
                    }
                    catch (PhoneReadException e)
                    {
                        Logged(e);
                        if (!IsPhoneReady()) return Step.PhoneLost;
                        if (attempt < 2) continue;
                        failures.Add(new Failure { Name = photo.Name, Reason = "휴대폰에서 읽지 못했습니다." });
                        break;
                    }
                    catch (StoreWriteException e)
                    {
                        Logged(e);
                        if (!PlaceExists()) return Step.PlaceLost;
                        long free = places.FreeBytes(chosen.Root);
                        if (free < photo.Size) return ShowSpace(totalBytes - doneBytes + SpareBytes, free);
                        if (attempt < 2) continue;
                        failures.Add(new Failure { Name = photo.Name, Reason = "보관할 곳에 저장하지 못했습니다." });
                        break;
                    }
                }
                if (refresh.ElapsedMilliseconds < 200) continue;
                refresh.Restart();
                ShowMoving(speed, 0);
            }
            return Step.Finished;
        }

        Step WaitForPhone()
        {
            PhoneState? shown = null;
            while (true)
            {
                var state = SafeCheck();
                if (state == PhoneState.Ready) return Step.Finding;
                if (state != shown) Show(Step.PhoneLost, s => s.Phone = state);
                shown = state;
                Pause();
            }
        }

        Step WaitForPlace()
        {
            Show(Step.PlaceLost);
            while (!PlaceExists()) Pause();
            return Step.Finding;
        }

        long shownNeeded, shownFree;
        string problem;

        Step ShowSpace(long needed, long free)
        {
            shownNeeded = needed;
            shownFree = free;
            return Step.NotEnoughSpace;
        }

        Step Trouble(string text)
        {
            problem = text;
            return Step.Problem;
        }

        Step Ask(Step step)
        {
            Show(step, s =>
            {
                s.NeededBytes = shownNeeded;
                s.FreeBytes = shownFree;
                s.Problem = problem;
            });
            return WaitForAnswer();
        }

        Step WaitForAnswer()
        {
            while (true)
            {
                var message = commands.Take(exit.Token);
                if (message.command != Command.Continue && message.command != Command.Back) continue;
                NewStop();
                if (message.command == Command.Continue)
                    return store == null ? Step.ConnectPhone : Step.Finding;
                return Step.ConnectPhone;
            }
        }

        void StartOver()
        {
            NewStop();
            while (commands.TryTake(out _)) { }
            chosen = null;
            store = null;
            todo = null;
            alreadyKept = done = total = 0;
            doneBytes = totalBytes = 0;
            lastSaved = null;
            started = false;
            failures.Clear();
        }

        // 사용자가 새로 시작할 때만 부릅니다. 다른 곳에서 부르면 방금 누른 '멈추기'가 사라질 수 있습니다.
        void NewStop()
        {
            stop = new CancellationTokenSource();
            if (exit.IsCancellationRequested) stop.Cancel();
        }

        void Pause()
        {
            if (stop.Token.WaitHandle.WaitOne(pollMs)) throw new OperationCanceledException();
        }

        PhoneState SafeCheck()
        {
            try { return phone.Check(); }
            catch (Exception e) { Logged(e); return PhoneState.NotConnected; }
        }

        bool IsPhoneReady() => SafeCheck() == PhoneState.Ready;

        bool PlaceExists() => chosen != null && Directory.Exists(chosen.Root);

        void ShowMoving(Speed speed, long currentBytes) => Show(Step.Moving, s =>
        {
            long bytes = doneBytes + currentBytes;
            s.Fraction = totalBytes == 0 ? 0 : Math.Min(1, (double)bytes / totalBytes);
            s.Remaining = speed.TimeFor(totalBytes - bytes);
        });

        void Show(Step step, Action<Snapshot> fill = null)
        {
            var snapshot = new Snapshot
            {
                Step = step,
                Chosen = chosen,
                Folder = store?.Folder,
                AlreadyKept = alreadyKept,
                Total = total,
                Done = done,
                LastSaved = lastSaved,
                Failures = failures.ToArray(),
            };
            fill?.Invoke(snapshot);
            Changed(snapshot);
        }

        /// <summary>지금까지의 평균 속도로 남은 시간을 어림합니다.</summary>
        sealed class Speed
        {
            readonly Stopwatch clock = Stopwatch.StartNew();
            long bytes;

            public void Add(int count) => bytes += count;

            public TimeSpan? TimeFor(long remaining)
            {
                if (clock.Elapsed.TotalSeconds < 5 || bytes == 0) return null;
                return TimeSpan.FromSeconds(clock.Elapsed.TotalSeconds * remaining / bytes);
            }
        }
    }
}
