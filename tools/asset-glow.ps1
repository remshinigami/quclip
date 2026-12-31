# Shared smooth, dithered radial glow helper for GDI+ artwork scripts.
# GDI+ PathGradientBrush shows hard concentric bands on dark backgrounds; this
# blends a smooth falloff directly into an opaque 32bpp bitmap with a tiny
# deterministic dither so the glow stays band-free.

if (-not ('Quclip.ArtGlow' -as [type])) {
    Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Quclip
{
    public static class ArtGlow
    {
        public static void Add(Bitmap bmp, int r, int g, int b, float cx, float cy, float rx, float ry, float alpha)
        {
            if (rx <= 0 || ry <= 0 || alpha <= 0) return;
            int w = bmp.Width, h = bmp.Height;
            var rect = new Rectangle(0, 0, w, h);
            var data = bmp.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                int stride = data.Stride;
                byte[] buf = new byte[stride * h];
                Marshal.Copy(data.Scan0, buf, 0, buf.Length);

                int minX = Math.Max(0, (int)Math.Floor(cx - rx));
                int maxX = Math.Min(w - 1, (int)Math.Ceiling(cx + rx));
                int minY = Math.Max(0, (int)Math.Floor(cy - ry));
                int maxY = Math.Min(h - 1, (int)Math.Ceiling(cy + ry));
                float maxAlpha = alpha / 255f;

                for (int y = minY; y <= maxY; y++)
                {
                    float dy = (y - cy) / ry;
                    int row = y * stride;
                    for (int x = minX; x <= maxX; x++)
                    {
                        float dx = (x - cx) / rx;
                        float d2 = dx * dx + dy * dy;
                        if (d2 >= 1f) continue;

                        float t = 1f - (float)Math.Sqrt(d2);
                        t = t * t * (3f - 2f * t);
                        float a = t * maxAlpha;

                        // deterministic per-pixel dither (+/- 0.5 of one 8-bit step)
                        uint hash = (uint)(x * 374761393 + y * 668265263);
                        hash = (hash ^ (hash >> 13)) * 1274126177u;
                        float noise = ((hash & 0xFFFF) / 65535f) - 0.5f;
                        float sa = a + noise / 255f;
                        if (sa <= 0f) continue;
                        if (sa > 1f) sa = 1f;

                        int i = row + x * 4;
                        if (buf[i + 3] == 0) continue; // keep transparent pixels transparent
                        float inv = 1f - sa;
                        buf[i + 0] = (byte)Math.Round(buf[i + 0] * inv + b * sa);
                        buf[i + 1] = (byte)Math.Round(buf[i + 1] * inv + g * sa);
                        buf[i + 2] = (byte)Math.Round(buf[i + 2] * inv + r * sa);
                    }
                }
                Marshal.Copy(buf, 0, data.Scan0, buf.Length);
            }
            finally
            {
                bmp.UnlockBits(data);
            }
        }
    }
}
'@
}

function Add-SmoothGlow($bitmap, [float]$cx, [float]$cy, [float]$rx, [float]$ry, [string]$hex, [int]$alpha) {
    $c = [System.Drawing.ColorTranslator]::FromHtml($hex)
    [Quclip.ArtGlow]::Add($bitmap, $c.R, $c.G, $c.B, $cx, $cy, $rx, $ry, [float]$alpha)
}
