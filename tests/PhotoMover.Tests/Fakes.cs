using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using PhotoMover.Core;

namespace PhotoMover.Tests
{
    /// <summary>선이 빠지거나 허용이 풀리는 상황을 흉내 내는 휴대폰입니다.</summary>
    sealed class FakePhone : IPhone
    {
        public volatile PhoneState State = PhoneState.Ready;
        public readonly List<PhonePhoto> Photos = new List<PhonePhoto>();
        public Action<PhonePhoto> OnOpen = _ => { };
        public Action OnFind = () => { };

        public PhonePhoto Add(string path, byte[] content, DateTime? modified = null)
        {
            var photo = new PhonePhoto
            {
                Path = path, Name = path.Split('/').Last(), Size = content.Length,
                Modified = modified ?? new DateTime(2023, 3, 4, 5, 6, 7),
            };
            photo.Open = () =>
            {
                OnOpen(photo);
                if (State != PhoneState.Ready) throw new IOException("unplugged");
                return new MemoryStream(content);
            };
            Photos.Add(photo);
            return photo;
        }

        public PhoneState Check() => State;

        public List<PhonePhoto> FindPhotos(Action<int> found, CancellationToken stop)
        {
            OnFind();
            return Photos.ToList();
        }

        public void Dispose() { }
    }

    sealed class FakePlaces : IPlaces
    {
        public Place Place;
        public long Free = long.MaxValue / 4;
        public List<Place> List() => new List<Place> { Place };
        public long FreeBytes(string root) => Free;
    }

    /// <summary>Flow를 실제처럼 별도 스레드에서 돌리고, 원하는 화면이 나올 때까지 기다립니다.</summary>
    sealed class Rig : IDisposable
    {
        public readonly string Base = Directory.CreateTempSubdirectory("photomover").FullName;
        public readonly FakePhone Phone = new FakePhone();
        public readonly FakePlaces Places = new FakePlaces();
        public readonly Flow Flow;
        public readonly List<Snapshot> History = new List<Snapshot>();
        readonly BlockingCollection<Snapshot> snapshots = new BlockingCollection<Snapshot>();
        readonly Thread worker;

        public string Root => Path.Combine(Base, "disk");
        public string Folder => Path.Combine(Root, PhotoStore.FolderName);

        public Rig()
        {
            Directory.CreateDirectory(Root);
            Places.Place = new Place { Title = "외장하드", Root = Root };
            Flow = new Flow(Phone, Places, 20);
            Flow.Changed += snapshots.Add;
            worker = new Thread(Flow.Run) { IsBackground = true };
        }

        public Snapshot WaitFor(Step step)
        {
            while (true)
            {
                if (!snapshots.TryTake(out var s, 5000))
                    throw new TimeoutException($"{step} 화면이 나오지 않았습니다. 지나온 화면: {string.Join(", ", History.Select(h => h.Step))}");
                History.Add(s);
                if (s.Step == step) return s;
            }
        }

        public Snapshot ToConfirm()
        {
            if (!worker.IsAlive) worker.Start();
            var choose = WaitFor(Step.ChoosePlace);
            Flow.Send(Command.ChoosePlace, choose.Places[0]);
            return WaitFor(Step.Confirm);
        }

        public void Begin()
        {
            ToConfirm();
            Flow.Send(Command.Start);
        }

        public void Launch() => worker.Start();

        public string[] Kept() => !Directory.Exists(Folder) ? new string[0] : Directory
            .GetFiles(Folder, "*", SearchOption.AllDirectories)
            .Where(f => !f.EndsWith(".tsv"))
            .Select(f => Path.GetRelativePath(Folder, f).Replace('\\', '/')).OrderBy(f => f, StringComparer.Ordinal).ToArray();

        public byte[] Read(string relative) => File.ReadAllBytes(Path.Combine(Folder, relative));

        public void Dispose()
        {
            Flow.Exit();
            if (worker.IsAlive && !worker.Join(3000)) throw new TimeoutException("작업 스레드가 끝나지 않았습니다.");
            Directory.Delete(Base, true);
        }
    }
}
