using System;

namespace PhotoMover.Core
{
    /// <summary>숫자를 어르신이 읽기 쉬운 말로 바꿉니다.</summary>
    public static class Words
    {
        public static string Size(long bytes)
        {
            const double giga = 1024d * 1024 * 1024;
            if (bytes >= 1000 * giga) return $"{bytes / giga / 1024:0.0}테라";
            if (bytes >= giga) return $"{bytes / giga:0}기가";
            return $"{Math.Max(0, bytes) / 1024 / 1024}메가";
        }

        public static string Remaining(TimeSpan? time)
        {
            if (time == null) return "남은 시간을 계산하고 있습니다";
            int minutes = (int)Math.Ceiling(time.Value.TotalMinutes);
            if (minutes <= 1) return "1분 안에 끝납니다";
            if (minutes < 60) return $"약 {minutes}분 남았습니다";
            return minutes % 60 == 0 ? $"약 {minutes / 60}시간 남았습니다" : $"약 {minutes / 60}시간 {minutes % 60}분 남았습니다";
        }

        public static string Count(int photos, int videos)
        {
            if (videos == 0) return $"사진 {photos:N0}장";
            if (photos == 0) return $"동영상 {videos:N0}개";
            return $"사진 {photos:N0}장과 동영상 {videos:N0}개";
        }
    }
}
