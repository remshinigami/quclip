using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace Quclip.Recording
{
    public static class ClipSaver
    {
        /// <summary>Base folder: Desktop\quclip.clips.</summary>
        public static string ClipsDirectory
        {
            get
            {
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                if (string.IsNullOrEmpty(desktop))
                    desktop = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Desktop");
                return Path.Combine(desktop, "quclip.clips");
            }
        }

        /// <summary>Normal recordings: Desktop\quclip.clips\clips.</summary>
        public static string NormalDirectory
        {
            get { return Path.Combine(ClipsDirectory, "clips"); }
        }

        /// <summary>Instant replay clips (last 2 / 5 minutes): Desktop\quclip.clips\reverse.</summary>
        public static string ReverseDirectory
        {
            get { return Path.Combine(ClipsDirectory, "reverse"); }
        }

        /// <summary>"my cool clip!" -> "my_cool_clip"</summary>
        public static string Slugify(string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return "";

            string decomposed = title.Trim().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder();
            bool lastUnderscore = false;

            foreach (char ch in decomposed)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;

                char c = char.ToLowerInvariant(ch);

                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))
                {
                    sb.Append(c);
                    lastUnderscore = false;
                }
                else if (c == '\'' || c == '\u2019')
                {
                    // apostrophes are dropped: "don't" -> "dont"
                }
                else if (char.IsLetterOrDigit(c))
                {
                    sb.Append(c);
                    lastUnderscore = false;
                }
                else
                {
                    // spaces, punctuation, symbols -> single underscore
                    if (!lastUnderscore && sb.Length > 0)
                    {
                        sb.Append('_');
                        lastUnderscore = true;
                    }
                }
            }

            string result = sb.ToString().Trim('_');
            if (result.Length > 80) result = result.Substring(0, 80).TrimEnd('_');
            return result;
        }

        /// <summary>
        /// True when the file is a complete MP4: a top-level 'moov' box is present and fully written.
        /// The live MP4 has mdat first and moov last, so an interrupted recording fails this check.
        /// </summary>
        public static bool IsFinalizedMp4(string path)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    long length = fs.Length;
                    long pos = 0;
                    var header = new byte[16];
                    for (int guard = 0; guard < 64 && pos + 8 <= length; guard++)
                    {
                        fs.Position = pos;
                        if (!ReadExactly(fs, header, 0, 8)) return false;

                        long size = ((long)header[0] << 24) | ((long)header[1] << 16) | ((long)header[2] << 8) | header[3];
                        string type = Encoding.ASCII.GetString(header, 4, 4);
                        long headerSize = 8;

                        if (size == 1)
                        {
                            if (!ReadExactly(fs, header, 8, 8)) return false;
                            size = 0;
                            for (int i = 8; i < 16; i++) size = (size << 8) | header[i];
                            headerSize = 16;
                        }

                        if (size == 0 || size < headerSize || pos + size > length) return false;
                        if (type == "moov") return true;
                        pos += size;
                    }
                }
            }
            catch { }
            return false;
        }

        private static bool ReadExactly(Stream stream, byte[] buffer, int offset, int count)
        {
            int total = 0;
            while (total < count)
            {
                int n = stream.Read(buffer, offset + total, count - total);
                if (n <= 0) return false;
                total += n;
            }
            return true;
        }

        /// <summary>
        /// Gives the finished recording its final name inside the clips folder.
        /// The MP4 is already complete, so this only moves the file (instant on the same volume).
        /// Returns the full path of the saved clip.
        /// </summary>
        public static string SaveInstant(string recordedPath, string title, string clipsDirectory)
        {
            if (string.IsNullOrEmpty(recordedPath) || !File.Exists(recordedPath) || new FileInfo(recordedPath).Length == 0)
                throw new InvalidOperationException("The recording was not created correctly.");

            if (!IsFinalizedMp4(recordedPath))
                throw new InvalidOperationException("The recording could not be finalized.");

            string slug = Slugify(title);
            if (slug.Length == 0) slug = "clip";

            Directory.CreateDirectory(clipsDirectory);

            string outputPath = Path.Combine(clipsDirectory, slug + ".mp4");
            for (int i = 2; File.Exists(outputPath); i++)
                outputPath = Path.Combine(clipsDirectory, slug + "_" + i + ".mp4");

            try
            {
                File.Move(recordedPath, outputPath);
            }
            catch (IOException)
            {
                // Different volume: File.Move cannot cross volumes, fall back to copy + delete.
                File.Copy(recordedPath, outputPath, false);
                try { File.Delete(recordedPath); } catch { }
            }

            return outputPath;
        }
    }
}
