using System;
using System.IO;
using System.Linq;
using System.Text;
using PhotoMover.Core;
using Xunit;

namespace PhotoMover.Tests
{
    public class FlowTests
    {
        static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

        [Fact]
        public void 모든_사진을_날짜별로_보관하고_원본은_건드리지_않는다()
        {
            using var rig = new Rig();
            rig.Phone.Add("DCIM/Camera/20240512_101010.jpg", Bytes("a"));
            rig.Phone.Add("Movies/clip.mp4", Bytes("video"));
            var confirm = rig.ToConfirm();
            Assert.Equal((1, 1), (confirm.NewPhotos, confirm.NewVideos));
            rig.Flow.Send(Command.Start);

            var end = rig.WaitFor(Step.Finished);
            Assert.Equal((2, 0), (end.Done, end.Failures.Count));
            Assert.Equal(new[] { "2023년/03월/clip.mp4", "2024년/05월/20240512_101010.jpg" }, rig.Kept());
            Assert.Equal(new DateTime(2023, 3, 4, 5, 6, 7), File.GetLastWriteTime(Path.Combine(rig.Folder, "2023년/03월/clip.mp4")));
            Assert.Equal(2, rig.Phone.Photos.Count);
        }

        [Fact]
        public void 옮기는_중에_선이_빠지면_알리고_다시_꽂으면_이어서_한다()
        {
            using var rig = new Rig();
            for (int i = 0; i < 5; i++) rig.Phone.Add($"DCIM/{i}.jpg", Bytes("photo" + i));
            int opened = 0;
            rig.Phone.OnOpen = _ => { if (++opened == 3) rig.Phone.State = PhoneState.NotConnected; };
            rig.Begin();

            Assert.Equal(2, rig.WaitFor(Step.PhoneLost).Done);
            rig.Phone.State = PhoneState.NeedsPermission;
            Assert.Equal(PhoneState.NeedsPermission, rig.WaitFor(Step.PhoneLost).Phone);
            rig.Phone.State = PhoneState.Ready;

            var end = rig.WaitFor(Step.Finished);
            Assert.Equal((5, 5, 0), (end.Done, end.Total, end.Failures.Count));
            Assert.Equal(5, rig.Kept().Length);
            Assert.Equal(6, opened); // 이미 옮긴 두 장은 다시 읽지 않습니다.
        }

        [Fact]
        public void 사진을_찾다가_선이_빠지면_완료라고_하지_않는다()
        {
            using var rig = new Rig();
            rig.Phone.OnFind = () => rig.Phone.State = PhoneState.NotConnected;
            rig.Launch();
            rig.Flow.Send(Command.ChoosePlace, rig.WaitFor(Step.ChoosePlace).Places[0]);
            rig.WaitFor(Step.PhoneLost);
            Assert.DoesNotContain(rig.History, s => s.Step == Step.Finished);
        }

        [Fact]
        public void 외장하드가_빠지면_알리고_다시_꽂으면_이어서_한다()
        {
            using var rig = new Rig();
            for (int i = 0; i < 4; i++) rig.Phone.Add($"DCIM/{i}.jpg", Bytes("photo" + i));
            var away = Path.Combine(rig.Base, "away");
            int opened = 0;
            rig.Phone.OnOpen = _ => { if (++opened == 3) Directory.Move(rig.Root, away); };
            rig.Begin();

            Assert.Equal(2, rig.WaitFor(Step.PlaceLost).Done);
            Directory.Move(away, rig.Root);
            Assert.Equal(4, rig.WaitFor(Step.Finished).Done);
            Assert.Equal(4, rig.Kept().Length);
        }

        [Fact]
        public void 덜_읽힌_사진은_보관하지_않고_실패로_알린다()
        {
            using var rig = new Rig();
            rig.Phone.Add("DCIM/good.jpg", Bytes("good"));
            var cut = rig.Phone.Add("DCIM/cut.jpg", Bytes("half"));
            cut.Size = 8; // 휴대폰은 8바이트라고 했는데 4바이트에서 조용히 끝나는 경우입니다.
            rig.Begin();

            var end = rig.WaitFor(Step.Finished);
            Assert.Equal((1, "cut.jpg"), (end.Done, end.Failures.Single().Name));
            Assert.Equal(new[] { "2023년/03월/good.jpg" }, rig.Kept());

            cut.Size = 4;
            rig.Flow.Send(Command.Continue);
            var retried = rig.WaitFor(Step.Finished);
            Assert.Equal((2, 0), (retried.Done, retried.Failures.Count));
        }

        [Fact]
        public void 이름이_같아도_내용이_다르면_둘_다_남긴다()
        {
            using var rig = new Rig();
            rig.Phone.Add("DCIM/a.jpg", Bytes("one"));
            rig.Phone.Add("Pictures/a.jpg", Bytes("two"));
            rig.Phone.Add("Download/a.jpg", Bytes("one"));
            rig.Begin();
            Assert.Equal(3, rig.WaitFor(Step.Finished).Done);
            Assert.Equal(new[] { "2023년/03월/a (2).jpg", "2023년/03월/a.jpg" }, rig.Kept());
            Assert.Equal(new[] { "one", "two" }, rig.Kept().Select(k => Encoding.UTF8.GetString(rig.Read(k))).OrderBy(t => t));
        }

        [Fact]
        public void 두_번째에는_새_사진만_옮기고_지워진_사진은_다시_보관한다()
        {
            using var rig = new Rig();
            rig.Phone.Add("DCIM/a.jpg", Bytes("a"));
            rig.Phone.Add("DCIM/b.jpg", Bytes("b"));
            rig.Begin();
            rig.WaitFor(Step.Finished);

            rig.Phone.Add("DCIM/c.jpg", Bytes("c"));
            File.Delete(Path.Combine(rig.Folder, "2023년/03월/a.jpg"));
            rig.Flow.Send(Command.Back);
            var confirm = rig.ToConfirm();
            Assert.Equal((2, 1), (confirm.NewPhotos, confirm.AlreadyKept));
            rig.Flow.Send(Command.Start);
            rig.WaitFor(Step.Finished);
            Assert.Equal(3, rig.Kept().Length);
        }

        [Fact]
        public void 멈추면_반쪽_파일이_남지_않고_이어서_할_수_있다()
        {
            using var rig = new Rig();
            for (int i = 0; i < 4; i++) rig.Phone.Add($"DCIM/{i}.jpg", Bytes("photo" + i));
            int opened = 0;
            rig.Phone.OnOpen = _ => { if (++opened == 2) rig.Flow.Stop(); };
            rig.Begin();
            Assert.Equal(1, rig.WaitFor(Step.Stopped).Done);
            Assert.Single(rig.Kept());
            rig.Flow.Send(Command.Continue);
            Assert.Equal(4, rig.WaitFor(Step.Finished).Done);
        }

        [Fact]
        public void 끊겨서_기다리는_동안에도_그만할_수_있다()
        {
            using var rig = new Rig();
            rig.Phone.Add("DCIM/a.jpg", Bytes("a"));
            rig.Phone.OnOpen = _ => rig.Phone.State = PhoneState.NotConnected;
            rig.Begin();
            rig.WaitFor(Step.PhoneLost);
            rig.Flow.Stop();
            rig.WaitFor(Step.Stopped);
        }

        [Fact]
        public void 자리가_모자라면_시작하기_전에_알린다()
        {
            using var rig = new Rig();
            rig.Phone.Add("DCIM/a.jpg", Bytes("a"));
            rig.Places.Free = 1000;
            rig.Launch();
            rig.Flow.Send(Command.ChoosePlace, rig.WaitFor(Step.ChoosePlace).Places[0]);
            Assert.Equal(1000, rig.WaitFor(Step.NotEnoughSpace).FreeBytes);
            rig.Flow.Send(Command.Back);
            rig.WaitFor(Step.ChoosePlace);
        }

        [Fact]
        public void 허용을_누르기_전과_후를_구분한다()
        {
            using var rig = new Rig();
            rig.Phone.State = PhoneState.NotConnected;
            rig.Launch();
            Assert.Equal(PhoneState.NotConnected, rig.WaitFor(Step.ConnectPhone).Phone);
            rig.Phone.State = PhoneState.NeedsPermission;
            Assert.Equal(PhoneState.NeedsPermission, rig.WaitFor(Step.ConnectPhone).Phone);
            rig.Phone.State = PhoneState.Ready;
            rig.WaitFor(Step.ChoosePlace);
        }
    }

    public class NameTests
    {
        [Theory]
        [InlineData("20240512_101010.jpg", "2024-05-12")]
        [InlineData("KakaoTalk_20231225_093011123.jpg", "2023-12-25")]
        [InlineData("Screenshot_2022-01-31-10-11-12.png", "2022-01-31")]
        [InlineData("20210203101112.jpg", "2021-02-03")]
        [InlineData("1715500000000.jpg", null)]
        [InlineData("20240231_1.jpg", null)]
        [InlineData("20990101_1.jpg", null)]
        [InlineData("IMG_0001.jpg", null)]
        public void 이름에서_날짜를_읽는다(string name, string expected) =>
            Assert.Equal(expected, PhotoDate.FromName(name)?.ToString("yyyy-MM-dd"));

        [Theory]
        [InlineData("a.JPG", true)]
        [InlineData("a.heic", true)]
        [InlineData("a.mp4", true)]
        [InlineData(".trashed-1-a.jpg", false)]
        [InlineData("a.txt", false)]
        public void 사진과_동영상만_고른다(string name, bool expected) => Assert.Equal(expected, MediaTypes.IsMedia(name));

        [Fact]
        public void 앱_폴더와_숨은_폴더는_건너뛴다()
        {
            Assert.False(MediaTypes.ShouldLookInside("Android", true));
            Assert.False(MediaTypes.ShouldLookInside(".thumbnails", false));
            Assert.True(MediaTypes.ShouldLookInside("DCIM", true));
        }

        [Fact]
        public void 남은_시간을_쉬운_말로_알린다()
        {
            Assert.Equal("1분 안에 끝납니다", Words.Remaining(TimeSpan.FromSeconds(20)));
            Assert.Equal("약 12분 남았습니다", Words.Remaining(TimeSpan.FromMinutes(11.5)));
            Assert.Equal("약 2시간 5분 남았습니다", Words.Remaining(TimeSpan.FromMinutes(125)));
        }
    }
}
