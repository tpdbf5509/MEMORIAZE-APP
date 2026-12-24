using System;
using System.Text.RegularExpressions;

namespace PhotoMover.Core
{
    public static class PhotoDate
    {
        // 갤럭시(20240512_123456.jpg), 카카오톡(KakaoTalk_20240512_...), 화면 캡처(Screenshot_2024-05-12-...) 이름을 읽습니다.
        static readonly Regex InName = new Regex(
            @"(?<!\d)((?:19|20)\d{2})([-_.]?)(0[1-9]|1[0-2])\2(0[1-9]|[12]\d|3[01])(?=\d{6}(?!\d)|\D|$)");

        /// <summary>사진을 넣을 폴더 이름입니다. 예: 2024년\05월</summary>
        public static string FolderFor(PhonePhoto photo)
        {
            var date = FromName(photo.Name) ?? photo.Modified;
            if (date == null || date.Value.Year < 1990) return "날짜 모름";
            return System.IO.Path.Combine($"{date.Value.Year}년", $"{date.Value.Month:00}월");
        }

        public static DateTime? FromName(string name)
        {
            var match = InName.Match(name);
            if (!match.Success) return null;
            int year = int.Parse(match.Groups[1].Value);
            int month = int.Parse(match.Groups[3].Value);
            int day = int.Parse(match.Groups[4].Value);
            if (day > DateTime.DaysInMonth(year, month)) return null;
            var date = new DateTime(year, month, day);
            return date > DateTime.Now.AddDays(1) ? (DateTime?)null : date;
        }
    }
}
