using System;
using System.IO;
using System.Reflection;
using System.Windows.Media;
using PhotoMover.Windows;

namespace PhotoMover.Screens
{
    /// <summary>실행 파일 안에 넣은 프리텐다드 글꼴을 꺼내 씁니다. 꺼내지 못하면 맑은 고딕으로 보입니다.</summary>
    static class Fonts
    {
        const string Fallback = "Malgun Gothic, Segoe UI Symbol";

        public static FontFamily Load()
        {
            try
            {
                var folder = Path.Combine(Path.GetDirectoryName(Log.FilePath), "글꼴");
                Directory.CreateDirectory(folder);
                foreach (var name in new[] { "Pretendard-Medium.otf", "Pretendard-Bold.otf" })
                    Extract(name, Path.Combine(folder, name));
                return new FontFamily(new Uri(folder + Path.DirectorySeparatorChar), "./#Pretendard, " + Fallback);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Log.Write(e);
                return new FontFamily(Fallback);
            }
        }

        static void Extract(string name, string path)
        {
            using (var source = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (File.Exists(path) && new FileInfo(path).Length == source.Length) return;
                using (var target = File.Create(path)) source.CopyTo(target);
            }
        }
    }
}
