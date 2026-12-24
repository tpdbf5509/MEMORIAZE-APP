using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using MediaDevices;
using PhotoMover.Core;

namespace PhotoMover.Windows
{
    /// <summary>USB 선으로 연결한 휴대폰입니다. 읽기만 하고, 휴대폰의 사진은 절대 지우거나 바꾸지 않습니다.</summary>
    public sealed class WpdPhone : IPhone
    {
        MediaDevice device;

        public PhoneState Check()
        {
            var connected = MediaDevice.GetDevices().Where(IsPhone).ToList();
            if (device != null && !connected.Contains(device)) Release();
            if (connected.Count == 0) return PhoneState.NotConnected;

            if (device != null && HasStorage(device)) return PhoneState.Ready;
            Release();

            foreach (var candidate in connected)
            {
                if (HasStorage(candidate))
                {
                    device = candidate;
                    return PhoneState.Ready;
                }
                Disconnect(candidate);
            }
            return PhoneState.NeedsPermission;
        }

        public List<PhonePhoto> FindPhotos(Action<int> found, CancellationToken stop)
        {
            if (Check() != PhoneState.Ready) throw new PhoneReadException("휴대폰이 연결되어 있지 않습니다.");
            var photos = new List<PhonePhoto>();
            foreach (var storage in device.GetRootDirectory().EnumerateDirectories())
                Look(storage, storage.Name, true, photos, found, stop);
            return photos;
        }

        static void Look(MediaDirectoryInfo folder, string path, bool top, List<PhonePhoto> photos, Action<int> found, CancellationToken stop)
        {
            var children = new List<MediaDirectoryInfo>();
            foreach (var item in folder.EnumerateFileSystemInfos())
            {
                stop.ThrowIfCancellationRequested();
                if (item is MediaDirectoryInfo child)
                {
                    if (MediaTypes.ShouldLookInside(child.Name, top)) children.Add(child);
                }
                else if (item is MediaFileInfo file && MediaTypes.IsMedia(file.Name))
                {
                    photos.Add(new PhonePhoto
                    {
                        Path = path + "\\" + file.Name,
                        Name = file.Name,
                        Size = (long)file.Length,
                        Modified = file.LastWriteTime ?? file.CreationTime,
                        Open = file.OpenRead,
                    });
                    found(photos.Count);
                }
            }
            foreach (var child in children)
                Look(child, path + "\\" + child.Name, false, photos, found, stop);
        }

        // USB 메모리와 외장하드도 목록에 나오므로 뺍니다.
        static bool IsPhone(MediaDevice d) =>
            d.DeviceId.IndexOf("wpdbusenum", StringComparison.OrdinalIgnoreCase) < 0;

        /// <summary>'허용'을 누르기 전에는 저장 공간이 비어 보입니다.</summary>
        static bool HasStorage(MediaDevice d)
        {
            try
            {
                if (!d.IsConnected) d.Connect(MediaDeviceAccess.GenericRead, MediaDeviceShare.Read | MediaDeviceShare.Write);
                return d.GetRootDirectory().EnumerateDirectories().Any(s => s.EnumerateDirectories().Any());
            }
            catch (Exception)
            {
                Forget(d);
                return false;
            }
        }

        void Release()
        {
            if (device != null) Disconnect(device);
            device = null;
        }

        static void Disconnect(MediaDevice d)
        {
            try { d.Disconnect(); }
            catch (Exception) { Forget(d); }
        }

        /// <summary>
        /// 선이 빠진 장치는 닫기도 실패해서 라이브러리가 계속 '연결됨'으로 기억합니다.
        /// 목록에서 지워야 다시 꽂았을 때 새로 연결합니다.
        /// </summary>
        static void Forget(MediaDevice d)
        {
            try { d.Disconnect(); }
            catch (Exception) { /* 이미 끊긴 장치입니다. */ }
            var known = typeof(MediaDevice).GetField("devices", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null);
            (known as List<MediaDevice>)?.Remove(d);
        }

        public void Dispose() => Release();
    }
}
