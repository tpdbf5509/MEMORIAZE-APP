using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace PhotoMover.Core
{
    public enum PhoneState
    {
        /// <summary>선이 연결되지 않았습니다.</summary>
        NotConnected,
        /// <summary>선은 연결됐지만 휴대폰에서 아직 '허용'을 누르지 않았습니다.</summary>
        NeedsPermission,
        Ready,
    }

    public interface IPhone : IDisposable
    {
        PhoneState Check();

        /// <summary>휴대폰의 사진과 동영상을 모두 찾습니다. found에는 지금까지 찾은 개수를 알립니다.</summary>
        List<PhonePhoto> FindPhotos(Action<int> found, CancellationToken stop);
    }

    public sealed class PhonePhoto
    {
        public string Path;
        public string Name;
        public long Size;
        public DateTime? Modified;
        public Func<Stream> Open;

        public bool IsVideo => MediaTypes.IsVideo(Name);
    }

    public static class MediaTypes
    {
        static readonly HashSet<string> Photos = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { ".jpg", ".jpeg", ".png", ".heic", ".heif", ".gif", ".webp", ".bmp", ".dng", ".tif", ".tiff", ".avif" };

        static readonly HashSet<string> Videos = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { ".mp4", ".mov", ".3gp", ".3g2", ".mkv", ".avi", ".m4v", ".webm", ".wmv", ".mpg", ".mpeg" };

        // Android 폴더에는 앱 임시 파일이 있고, 나머지는 소리 파일 폴더입니다.
        static readonly HashSet<string> SkippedTopFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "Android", "Alarms", "Audiobooks", "Music", "Notifications", "Podcasts", "Ringtones" };

        public static bool IsVideo(string name) => Videos.Contains(Extension(name));

        // 점으로 시작하는 파일은 휴지통이나 미리보기 파일입니다.
        public static bool IsMedia(string name) =>
            !name.StartsWith(".") && (Photos.Contains(Extension(name)) || Videos.Contains(Extension(name)));

        public static bool ShouldLookInside(string folderName, bool isTopFolder) =>
            !folderName.StartsWith(".") && !(isTopFolder && SkippedTopFolders.Contains(folderName));

        static string Extension(string name)
        {
            int dot = name.LastIndexOf('.');
            return dot < 0 ? "" : name.Substring(dot);
        }
    }

    /// <summary>컴퓨터의 폴더를 휴대폰처럼 다룹니다. 연습 모드와 시험에서 씁니다.</summary>
    public sealed class FolderPhone : IPhone
    {
        readonly string folder;

        public FolderPhone(string folder) { this.folder = folder; }

        public PhoneState Check() => Directory.Exists(folder) ? PhoneState.Ready : PhoneState.NotConnected;

        public List<PhonePhoto> FindPhotos(Action<int> found, CancellationToken stop)
        {
            var photos = new List<PhonePhoto>();
            Look(new DirectoryInfo(folder), true, photos, found, stop);
            return photos;
        }

        void Look(DirectoryInfo directory, bool top, List<PhonePhoto> photos, Action<int> found, CancellationToken stop)
        {
            foreach (var file in directory.GetFiles().Where(f => MediaTypes.IsMedia(f.Name)))
            {
                stop.ThrowIfCancellationRequested();
                photos.Add(new PhonePhoto
                {
                    Path = file.FullName.Substring(folder.Length),
                    Name = file.Name,
                    Size = file.Length,
                    Modified = file.LastWriteTime,
                    Open = file.OpenRead,
                });
                found(photos.Count);
            }
            foreach (var child in directory.GetDirectories().Where(d => MediaTypes.ShouldLookInside(d.Name, top)))
                Look(child, false, photos, found, stop);
        }

        public void Dispose() { }
    }
}
