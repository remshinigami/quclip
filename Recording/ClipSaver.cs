using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Quclip.Recording
{
    public static class ClipSaver
    {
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

        private static bool IsUsableWav(string path)
        {
            try { return !string.IsNullOrEmpty(path) && File.Exists(path) && new FileInfo(path).Length > 44; }
            catch { return false; }
        }

        private static string SanitizeMeta(string title)
        {
            var clean = new string((title ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
            return clean.Replace("\"", "'");
        }

        /// <summary>
        /// Muxes the temp video + recorded audio into the final mp4 inside the clips folder.
        /// Returns the full path of the saved clip.
        /// </summary>
        public static async Task<string> SaveAsync(
            string videoPath, string systemWav, string micWav, string title,
            DateTime? videoStartedAt, DateTime? audioStartedAt, string clipsDirectory)
        {
            if (!File.Exists(videoPath) || new FileInfo(videoPath).Length == 0)
                throw new InvalidOperationException("The video was not recorded correctly.");

            string slug = Slugify(title);
            if (slug.Length == 0) slug = "clip";

            Directory.CreateDirectory(clipsDirectory);

            string outputPath = Path.Combine(clipsDirectory, slug + ".mp4");
            for (int i = 2; File.Exists(outputPath); i++)
                outputPath = Path.Combine(clipsDirectory, slug + "_" + i + ".mp4");

            var audios = new List<string>();
            if (IsUsableWav(systemWav)) audios.Add(systemWav);
            if (IsUsableWav(micWav)) audios.Add(micWav);

            double offset = 0;
            if (audios.Count > 0 && videoStartedAt.HasValue && audioStartedAt.HasValue)
            {
                double d = (audioStartedAt.Value - videoStartedAt.Value).TotalSeconds;
                if (d > 0.02) offset = Math.Min(d, 3.0);
            }
            string offsetArg = offset > 0
                ? "-itsoffset " + offset.ToString("0.000", CultureInfo.InvariantCulture) + " "
                : "";

            var sb = new StringBuilder();
            sb.Append("-hide_banner -loglevel error -y -nostats ");
            sb.Append("-i ").Append(Ffmpeg.Quote(videoPath)).Append(" ");

            if (audios.Count == 2)
            {
                sb.Append(offsetArg).Append("-i ").Append(Ffmpeg.Quote(audios[0])).Append(" ");
                sb.Append(offsetArg).Append("-i ").Append(Ffmpeg.Quote(audios[1])).Append(" ");
                sb.Append("-filter_complex \"");
                sb.Append("[1:a]aformat=sample_rates=48000:channel_layouts=stereo[s];");
                sb.Append("[2:a]aformat=sample_rates=48000:channel_layouts=stereo[m];");
                sb.Append("[s][m]amix=inputs=2:duration=longest:normalize=0,alimiter=limit=0.95:level=disabled[a]");
                sb.Append("\" ");
                sb.Append("-map 0:v:0 -map \"[a]\" ");
                sb.Append("-c:v copy -c:a aac -b:a 160k -ar 48000 -shortest ");
            }
            else if (audios.Count == 1)
            {
                sb.Append(offsetArg).Append("-i ").Append(Ffmpeg.Quote(audios[0])).Append(" ");
                sb.Append("-map 0:v:0 -map 1:a:0 ");
                sb.Append("-c:v copy -c:a aac -b:a 160k -ar 48000 -shortest ");
            }
            else
            {
                sb.Append("-map 0:v:0 -c:v copy -an ");
            }

            sb.Append("-metadata title=").Append(Ffmpeg.Quote(SanitizeMeta(title))).Append(" ");
            sb.Append("-movflags +faststart -f mp4 ").Append(Ffmpeg.Quote(outputPath));

            var (exitCode, stderr) = await Ffmpeg.RunAsync(sb.ToString(), 300000);

            if (exitCode != 0 || !File.Exists(outputPath) || new FileInfo(outputPath).Length == 0)
            {
                var lines = (stderr ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                string detail = lines.Length > 0 ? lines[lines.Length - 1] : ("exit code " + exitCode);
                try { if (File.Exists(outputPath)) File.Delete(outputPath); } catch { }
                throw new InvalidOperationException("Save failed: " + detail);
            }

            return outputPath;
        }
    }
}
