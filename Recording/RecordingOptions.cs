using System;
using System.IO;

namespace Quclip.Recording
{
    /// <summary>User-recordable quality options, persisted in %APPDATA%\quclip\settings.txt.</summary>
    public sealed class RecordingOptions
    {
        public int Height { get; set; }
        public int Fps { get; set; }

        public RecordingOptions()
        {
            Height = 1080;
            Fps = 30;
        }

        private static string FilePath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "quclip", "settings.txt");
            }
        }

        public static RecordingOptions Load()
        {
            var o = new RecordingOptions();
            try
            {
                if (!File.Exists(FilePath)) return o;
                foreach (var raw in File.ReadAllLines(FilePath))
                {
                    var kv = raw.Split('=');
                    if (kv.Length != 2) continue;
                    string k = kv[0].Trim();
                    int n;
                    if (!int.TryParse(kv[1].Trim(), out n)) continue;

                    if (k == "height" && (n == 720 || n == 1080)) o.Height = n;
                    else if (k == "fps" && (n == 30 || n == 60)) o.Fps = n;
                }
            }
            catch { }
            return o;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllText(FilePath, "height=" + Height + "\r\nfps=" + Fps + "\r\n");
            }
            catch { }
        }
    }
}
