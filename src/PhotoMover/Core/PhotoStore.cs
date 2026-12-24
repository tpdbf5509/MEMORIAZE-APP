using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace PhotoMover.Core
{
    /// <summary>휴대폰에서 읽는 중에 생긴 문제입니다.</summary>
    public sealed class PhoneReadException : Exception
    {
        public PhoneReadException(string message, Exception inner = null) : base(message, inner) { }
    }

    /// <summary>보관할 곳에 쓰는 중에 생긴 문제입니다.</summary>
    public sealed class StoreWriteException : Exception
    {
        public StoreWriteException(string message, Exception inner = null) : base(message, inner) { }
    }

    /// <summary>
    /// 사진 보관함 폴더입니다. 임시 파일로 받은 뒤 내용이 같은지 확인하고 나서야 제 이름을 붙입니다.
    /// 그래서 중간에 끊겨도 반쪽짜리 사진이 남지 않습니다.
    /// </summary>
    public sealed class PhotoStore
    {
        public const string FolderName = "사진 보관함";
        const string RecordName = "보관기록.tsv";
        const string TempName = "옮기는 중.part";

        readonly Dictionary<string, string> stored = new Dictionary<string, string>();
        readonly byte[] buffer = new byte[256 * 1024];

        public string Root { get; }
        public string Folder { get; }
        string RecordPath => Path.Combine(Folder, RecordName);
        string TempPath => Path.Combine(Folder, TempName);

        public PhotoStore(string root)
        {
            Root = root;
            Folder = Path.Combine(root, FolderName);
        }

        public void Prepare()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                stored.Clear();
                if (!File.Exists(RecordPath)) return;
                foreach (var line in File.ReadAllLines(RecordPath, Encoding.UTF8))
                {
                    int split = line.LastIndexOf('\t');
                    if (split > 0) stored[line.Substring(0, split)] = line.Substring(split + 1);
                }
            }
            catch (Exception e) when (IsFileProblem(e))
            {
                throw new StoreWriteException("보관함을 열지 못했습니다.", e);
            }
        }

        /// <summary>전에 보관했고 그 파일이 지금도 그대로 있으면 true입니다.</summary>
        public bool Has(PhonePhoto photo)
        {
            if (!stored.TryGetValue(Key(photo), out var relative)) return false;
            var file = new FileInfo(Path.Combine(Folder, relative));
            return file.Exists && file.Length == photo.Size;
        }

        /// <summary>사진 한 장을 보관하고, 보관한 파일의 경로를 돌려줍니다.</summary>
        public string Save(PhonePhoto photo, Action<int> copiedBytes, CancellationToken stop)
        {
            try
            {
                var hash = Receive(photo, copiedBytes, stop);
                return Write(() => Keep(photo, hash));
            }
            finally
            {
                DeleteTemp();
            }
        }

        byte[] Receive(PhonePhoto photo, Action<int> copiedBytes, CancellationToken stop)
        {
            long total = 0;
            using (var sha = SHA256.Create())
            using (var source = Read(photo.Open))
            using (var target = Write(() => new FileStream(TempPath, FileMode.Create, FileAccess.Write, FileShare.None)))
            {
                while (true)
                {
                    stop.ThrowIfCancellationRequested();
                    int count = Read(() => source.Read(buffer, 0, buffer.Length));
                    if (count == 0) break;
                    sha.TransformBlock(buffer, 0, count, null, 0);
                    Write(() => { target.Write(buffer, 0, count); return 0; });
                    total += count;
                    copiedBytes(count);
                }
                Write(() => { target.Flush(true); return 0; });
                sha.TransformFinalBlock(buffer, 0, 0);

                // 선이 빠져도 오류 없이 '끝'으로 보고되는 경우가 있어 크기를 꼭 비교합니다.
                if (total == 0 || total != photo.Size)
                    throw new PhoneReadException($"사진을 끝까지 읽지 못했습니다. ({total:N0} / {photo.Size:N0})");
                return sha.Hash;
            }
        }

        string Keep(PhonePhoto photo, byte[] hash)
        {
            if (!HashOf(TempPath).SequenceEqual(hash))
                throw new StoreWriteException("보관한 사진이 원본과 다릅니다.");

            var folder = PhotoDate.FolderFor(photo);
            Directory.CreateDirectory(Path.Combine(Folder, folder));

            var name = SafeName(photo.Name);
            for (int number = 1; ; number++)
            {
                var candidate = number == 1
                    ? name
                    : $"{Path.GetFileNameWithoutExtension(name)} ({number}){Path.GetExtension(name)}";
                var relative = Path.Combine(folder, candidate);
                var full = Path.Combine(Folder, relative);

                if (File.Exists(full))
                {
                    bool same = new FileInfo(full).Length == photo.Size && HashOf(full).SequenceEqual(hash);
                    if (!same) continue;
                }
                else
                {
                    if (photo.Modified is DateTime modified && modified.Year >= 1990)
                        File.SetLastWriteTime(TempPath, modified);
                    File.Move(TempPath, full);
                }
                Record(photo, relative);
                return full;
            }
        }

        void Record(PhonePhoto photo, string relative)
        {
            bool isNew = !File.Exists(RecordPath);
            File.AppendAllText(RecordPath, Key(photo) + "\t" + relative + "\n", new UTF8Encoding(false));
            if (isNew) File.SetAttributes(RecordPath, FileAttributes.Hidden);
            stored[Key(photo)] = relative;
        }

        void DeleteTemp()
        {
            try { File.Delete(TempPath); }
            catch (Exception e) when (IsFileProblem(e)) { /* 외장하드가 빠진 경우입니다. 다음에 덮어씁니다. */ }
        }

        static string Key(PhonePhoto photo) => string.Join("\t",
            photo.Path.Replace('\t', ' ').Replace('\n', ' '),
            photo.Size.ToString(CultureInfo.InvariantCulture),
            photo.Modified?.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) ?? "");

        static byte[] HashOf(string path)
        {
            using (var sha = SHA256.Create())
            using (var file = File.OpenRead(path))
                return sha.ComputeHash(file);
        }

        static readonly char[] Forbidden = "<>:\"/\\|?*".ToCharArray();

        static string SafeName(string name)
        {
            var clean = new string(name.Select(c => c < 32 || Forbidden.Contains(c) ? '_' : c).ToArray());
            var extension = Path.GetExtension(clean);
            var stem = Path.GetFileNameWithoutExtension(clean);
            if (stem.Length > 120) stem = stem.Substring(0, 120);
            return stem + extension;
        }

        static T Read<T>(Func<T> action)
        {
            try { return action(); }
            catch (Exception e) { throw new PhoneReadException("휴대폰에서 사진을 읽지 못했습니다.", e); }
        }

        static T Write<T>(Func<T> action)
        {
            try { return action(); }
            catch (Exception e) when (IsFileProblem(e)) { throw new StoreWriteException("사진을 저장하지 못했습니다.", e); }
        }

        static bool IsFileProblem(Exception e) => e is IOException || e is UnauthorizedAccessException;
    }
}
