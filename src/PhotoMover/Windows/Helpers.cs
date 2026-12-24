using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Speech.Synthesis;

namespace PhotoMover.Windows
{
    /// <summary>중요한 순간을 한국어 목소리로 알립니다. 한국어 음성이 없는 컴퓨터에서는 조용히 넘어갑니다.</summary>
    public sealed class Voice
    {
        readonly SpeechSynthesizer speaker;
        bool enabled = true;

        public Voice()
        {
            try
            {
                var candidate = new SpeechSynthesizer();
                var korean = candidate.GetInstalledVoices(new CultureInfo("ko-KR")).FirstOrDefault(v => v.Enabled);
                if (korean == null) { candidate.Dispose(); return; }
                candidate.SelectVoice(korean.VoiceInfo.Name);
                candidate.SetOutputToDefaultAudioDevice();
                candidate.Rate = -1;
                speaker = candidate;
            }
            catch (Exception e)
            {
                Log.Write(e); // 스피커나 음성이 없어도 사진 옮기기는 되어야 합니다.
            }
        }

        public bool Available => speaker != null;

        public bool Enabled
        {
            get => enabled;
            set
            {
                enabled = value;
                if (!value) speaker?.SpeakAsyncCancelAll();
            }
        }

        public void Say(string text)
        {
            if (speaker == null || !enabled) return;
            speaker.SpeakAsyncCancelAll();
            speaker.SpeakAsync(text);
        }
    }

    /// <summary>옮기는 동안 컴퓨터가 잠들지 않게 합니다.</summary>
    public static class Awake
    {
        const uint Continuous = 0x80000000, SystemRequired = 1, DisplayRequired = 2;

        public static void Keep(bool on) => SetThreadExecutionState(on ? Continuous | SystemRequired | DisplayRequired : Continuous);

        [DllImport("kernel32.dll")]
        static extern uint SetThreadExecutionState(uint flags);
    }

    /// <summary>문제가 생겼을 때 가족이 살펴볼 수 있는 기록입니다.</summary>
    public static class Log
    {
        static readonly object Gate = new object();

        public static string FilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "사진옮기기", "기록.txt");

        public static void Write(Exception e)
        {
            lock (Gate)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                    if (File.Exists(FilePath) && new FileInfo(FilePath).Length > 1024 * 1024) File.Delete(FilePath);
                    File.AppendAllText(FilePath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {e}\r\n\r\n");
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                {
                    // 기록을 못 남겨도 프로그램은 계속합니다.
                }
            }
        }
    }
}
