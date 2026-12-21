using System;
using System.Globalization;
using System.IO;
using System.Text;
using TwitchLeecher.Core.Models;
using TwitchLeecher.Services.Interfaces;
using TwitchLeecher.Shared.Extensions;

namespace TwitchLeecher.Services.Services
{
    internal class FilenameService : IFilenameService
    {
        #region Fields

        private static readonly char[] AdditionalInvalidChars = { '"', '<', '>', '|', '*', '?', ':' };

        #endregion Fields

        #region Methods

        public string SubstituteWildcards(string filename, TwitchVideo video, TwitchVideoQuality quality, TimeSpan? cropStart = null, TimeSpan? cropEnd = null)
        {
            if (video == null)
            {
                throw new ArgumentNullException(nameof(video));
            }

            if (string.IsNullOrWhiteSpace(filename))
            {
                return filename;
            }

            string result = filename;

            DateTime recorded = video.RecordedDate;

            TimeSpan selectedCropStart = cropStart ?? TimeSpan.Zero;
            TimeSpan selectedCropEnd = cropEnd ?? video.Length;

            result = result.Replace(FilenameWildcards.ID, video.Id);
            result = result.Replace(FilenameWildcards.CHANNEL, video.Channel);
            result = result.Replace(FilenameWildcards.TITLE, video.Title);
            result = result.Replace(FilenameWildcards.RES, quality.Resolution);
            result = result.Replace(FilenameWildcards.YEAR, recorded.ToString("yyyy", CultureInfo.InvariantCulture));
            result = result.Replace(FilenameWildcards.MONTH, recorded.ToString("MM", CultureInfo.InvariantCulture));
            result = result.Replace(FilenameWildcards.DAY, recorded.ToString("dd", CultureInfo.InvariantCulture));
            result = result.Replace(FilenameWildcards.HOUR24, recorded.ToString("HH", CultureInfo.InvariantCulture));
            result = result.Replace(FilenameWildcards.HOUR, recorded.ToString("hh", CultureInfo.InvariantCulture));
            result = result.Replace(FilenameWildcards.MINUTES, recorded.ToString("mm", CultureInfo.InvariantCulture));
            result = result.Replace(FilenameWildcards.SECONDS, recorded.ToString("ss", CultureInfo.InvariantCulture));
            result = result.Replace(FilenameWildcards.AMPM, recorded.ToString("tt", CultureInfo.InvariantCulture));
            result = result.Replace(FilenameWildcards.START, selectedCropStart.ToShortDaylessString());
            result = result.Replace(FilenameWildcards.END, selectedCropEnd.ToShortDaylessString());

            result = SubstituteInvalidChars(result, "_");

            return result;
        }

        public string SubstituteInvalidChars(string filename, string replaceStr)
        {
            if (string.IsNullOrWhiteSpace(filename))
            {
                return filename;
            }

            if (string.IsNullOrEmpty(replaceStr))
            {
                throw new ArgumentNullException(nameof(replaceStr));
            }

            foreach (char c in Path.GetInvalidFileNameChars())
            {
                filename = filename.Replace(c.ToString(), replaceStr);
            }

            foreach (char c in AdditionalInvalidChars)
            {
                filename = filename.Replace(c.ToString(), replaceStr);
            }

            return filename;
        }

        // Windows allows 255 characters per name, Linux and macOS 255 bytes (a Japanese character is 3).
        // 200 leaves room for the extension and for ".compressing.mp4", ".chat.html" and ".info.json".
        private const int MAX_NAME_LENGTH = 200;

        private static string LimitLength(string name)
        {
            int length = 0;
            int end = 0;

            foreach (Rune rune in name.EnumerateRunes())
            {
                length += OperatingSystem.IsWindows() ? rune.Utf16SequenceLength : rune.Utf8SequenceLength;

                if (length > MAX_NAME_LENGTH)
                {
                    return name.Substring(0, end).TrimEnd(' ', '.');
                }

                end += rune.Utf16SequenceLength;
            }

            return name;
        }

        public string EnsureExtension(string filename, bool disableConversion)
        {
            if (string.IsNullOrWhiteSpace(filename))
            {
                return filename;
            }

            filename = AddExtension(filename, disableConversion);
            string extension = Path.GetExtension(filename);

            return LimitLength(filename.Substring(0, filename.Length - extension.Length)) + extension;
        }

        private static string AddExtension(string filename, bool disableConversion)
        {
            if (disableConversion)
            {
                // .ts by default; .mp4 stays, for Twitch's newer VODs whose stream is MP4. (Before, ".mp4" became
                // "name.mp4.ts", because the branch that swapped the extension could never be reached.)
                if (filename.EndsWith(".ts") || filename.EndsWith(".mp4"))
                {
                    return filename;
                }

                return filename.EndsWith(".mkv") ? Path.ChangeExtension(filename, ".ts") : filename + ".ts";
            }
            else if (!disableConversion && (!filename.EndsWith(".mp4") && !filename.EndsWith(".mkv")))
            {
                return filename + ".mp4";
            }
            else if (!disableConversion && filename.EndsWith(".ts"))
            {
                return Path.ChangeExtension(filename, ".mp4");
            }

            return filename;
        }

        #endregion Methods
    }
}