using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using PhotoMover.Core;

namespace PhotoMover.Windows
{
    /// <summary>외장하드와 이 컴퓨터에서 보관할 곳을 찾습니다.</summary>
    public sealed class Drives : IPlaces
    {
        public List<Place> List()
        {
            var places = new List<Place>();
            var system = Path.GetPathRoot(Environment.SystemDirectory);

            foreach (var drive in DriveInfo.GetDrives())
            {
                try
                {
                    if (drive.DriveType != DriveType.Fixed && drive.DriveType != DriveType.Removable) continue;
                    if (!drive.IsReady || string.Equals(drive.Name, system, StringComparison.OrdinalIgnoreCase)) continue;
                    bool external = drive.DriveType == DriveType.Removable || IsUsb(drive.Name);
                    var letter = drive.Name.TrimEnd('\\');
                    var label = string.IsNullOrWhiteSpace(drive.VolumeLabel) ? letter : $"{drive.VolumeLabel} {letter}";
                    places.Add(new Place
                    {
                        Title = (external ? "외장하드" : "컴퓨터의 다른 저장 공간") + $" ({label})",
                        Root = drive.Name,
                        FreeBytes = drive.AvailableFreeSpace,
                        TotalBytes = drive.TotalSize,
                        IsExternal = external,
                        HasFourGigabyteLimit = drive.DriveFormat.StartsWith("FAT", StringComparison.OrdinalIgnoreCase),
                    });
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    // 막 꽂았거나 잠긴 드라이브입니다. 다음 확인 때 다시 봅니다.
                }
            }

            var computer = ComputerFolder();
            var home = new DriveInfo(Path.GetPathRoot(computer));
            places.Add(new Place { Title = "이 컴퓨터", Root = computer, FreeBytes = home.AvailableFreeSpace, TotalBytes = home.TotalSize });
            return places.OrderByDescending(p => p.IsExternal).ToList();
        }

        public long FreeBytes(string root) => new DriveInfo(Path.GetPathRoot(root)).AvailableFreeSpace;

        static string ComputerFolder()
        {
            var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            // 사진 폴더가 OneDrive 안에 있으면 사진이 모두 인터넷으로 올라가 용량이 금방 찹니다.
            bool usable = Directory.Exists(pictures) && pictures.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) < 0;
            return usable ? pictures : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }

        // 외장하드는 윈도우에서 '고정 디스크'로 보이므로 USB 연결인지 직접 물어봅니다.
        static bool IsUsb(string driveName)
        {
            using (var handle = CreateFile(@"\\.\" + driveName.TrimEnd('\\'), 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                if (handle.IsInvalid) return false;
                var query = new byte[12]; // StorageDeviceProperty, PropertyStandardQuery
                var answer = new byte[1024];
                const uint queryProperty = 0x002D1400;
                const int busTypeOffset = 28, busTypeUsb = 7;
                return DeviceIoControl(handle, queryProperty, query, query.Length, answer, answer.Length, out int size, IntPtr.Zero)
                    && size > busTypeOffset && answer[busTypeOffset] == busTypeUsb;
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint mode, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(SafeFileHandle handle, uint code, byte[] input, int inputSize, byte[] output, int outputSize, out int returned, IntPtr overlapped);
    }
}
