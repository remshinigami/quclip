using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Quclip
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            DispatcherUnhandledException += (s, args) =>
            {
                MessageBox.Show(args.Exception.Message, "quclip", MessageBoxButton.OK, MessageBoxImage.Warning);
                args.Handled = true;
            };

            // Dev utility: `quclip.exe --render <outDir>` renders the UI states to PNG and exits.
            if (e.Args.Length >= 2 && e.Args[0] == "--render")
            {
                try { RenderPreview(e.Args[1]); }
                catch (Exception ex)
                {
                    try { File.WriteAllText(Path.Combine(e.Args[1], "render-error.txt"), ex.ToString()); } catch { }
                }
                Shutdown();
                return;
            }

            var window = new MainWindow();
            window.Show();
        }

        private static void RenderPreview(string outDir)
        {
            Directory.CreateDirectory(outDir);
            var win = new MainWindow(true)
            {
                ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -4000,
                Top = -4000,
            };
            win.Show();
            win.UpdateLayout();
            RenderOne(win, Path.Combine(outDir, "idle.png"));

            win.PreviewOpenSettings(true);
            win.UpdateLayout();
            RenderOne(win, Path.Combine(outDir, "settings.png"));

            win.PreviewOpenSettings(false);
            win.PreviewRecording();
            win.UpdateLayout();
            RenderOne(win, Path.Combine(outDir, "recording.png"));

            win.PreviewIdle();
            win.PreviewClipNaming();
            win.UpdateLayout();
            RenderOne(win, Path.Combine(outDir, "clipname.png"));

            win.PreviewIdle();
            win.Close();
        }

        private static void RenderOne(Window win, string path)
        {
            int w = (int)Math.Ceiling(win.ActualWidth);
            int h = (int)Math.Ceiling(win.ActualHeight);
            var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(win);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using (var fs = File.Create(path)) enc.Save(fs);
        }
    }
}
