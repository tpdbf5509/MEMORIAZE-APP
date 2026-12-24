using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows;
using PhotoMover.Core;
using PhotoMover.Screens;
using PhotoMover.Windows;

namespace PhotoMover
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
                new AssemblyName(e.Name).Name == "MediaDevices" ? LoadEmbedded("MediaDevices.dll") : null;
            AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Write(e.ExceptionObject as Exception);

            using (new Mutex(true, "PhotoMover.SingleWindow", out bool first))
            {
                if (!first)
                {
                    MessageBox.Show("사진 옮기기가 이미 열려 있습니다.", "사진 옮기기");
                    return;
                }
                Start(args);
            }
        }

        // MediaDevices를 쓰는 코드는 위의 AssemblyResolve가 등록된 뒤에 불려야 합니다.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Start(string[] args)
        {
            // 연습 모드: 사진옮기기.exe --demo C:\연습사진
            int demo = Array.IndexOf(args, "--demo");
            var flow = new Flow(
                demo >= 0 && args.Length > demo + 1 ? new FolderPhone(args[demo + 1]) : (IPhone)new WpdPhone(),
                new Drives());
            flow.Logged += Log.Write;

            var app = new Application();
            app.DispatcherUnhandledException += (_, e) =>
            {
                Log.Write(e.Exception);
                MessageBox.Show("화면에 문제가 생겨 프로그램을 닫습니다.\n보관한 사진은 안전합니다. 다시 열면 이어서 옮길 수 있습니다.", "사진 옮기기");
            };
            app.Run(new MainWindow(flow));
        }

        static Assembly LoadEmbedded(string name)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            using (var memory = new MemoryStream())
            {
                stream.CopyTo(memory);
                return Assembly.Load(memory.ToArray());
            }
        }
    }
}
