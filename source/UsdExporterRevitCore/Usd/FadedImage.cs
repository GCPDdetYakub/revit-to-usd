// SPDX-FileCopyrightText: Copyright (c) 2026 GCPD
// SPDX-License-Identifier: Apache-2.0
//
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace UsdExporterRevitCore
{
// Revit shows an image with a fade below 100 % mixed with the base color: image * fade + color * (1 - fade).
// USD and MDL have no such input, so the mixed image is written as a file of its own.
internal static class FadedImage
{
    // planned image -> source image, base color (sRGB, 0..1) and fade
    private static readonly Dictionary<string, (string File, double Red, double Green, double Blue, double Fade)> planned =
        new Dictionary<string, (string, double, double, double, double)>();

    public static void Initialize()
    {
        planned.Clear();
    }

    // Path of the mixed image; it is created when the textures are copied (only for the materials in use).
    public static string Plan(string file, double red, double green, double blue, double fade)
    {
        var source = (file, red, green, blue, fade);
        foreach (var p in planned)
        {
            if (p.Value == source)
            {
                return p.Key;
            }
        }
        string path = ExportManager.OvTempFolder.Replace("\\", "/") + $"/faded_{planned.Count}.png";
        planned.Add(path, source);
        return path;
    }

    public static void Create(string path)
    {
        if (!planned.TryGetValue(path, out var source) || File.Exists(path))
        {
            return;
        }
        try
        {
            using (Bitmap image = new Bitmap(source.File))
            using (Bitmap mixed = mix(image, source.Red, source.Green, source.Blue, source.Fade))
            {
                mixed.Save(path, ImageFormat.Png);
            }
        }
        catch (Exception e)
        {
            usd.exporter.revit.log.warning($"Cannot mix the image \"{source.File}\" with its color: {e.Message}");
        }
    }

    // The mix is made in sRGB, as Revit shows it; the alpha of the image is kept.
    public static Bitmap mix(Bitmap image, double red, double green, double blue, double fade)
    {
        int width = image.Width;
        int height = image.Height;
        Bitmap result = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(result))
        {
            g.DrawImage(image, new Rectangle(0, 0, width, height));
        }
        BitmapData data = result.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        byte[] pixels = new byte[data.Stride * height];
        Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
        double keep = Math.Max(0.0, Math.Min(1.0, fade));
        // BGRA
        double[] color = { blue * 255.0 * (1.0 - keep), green * 255.0 * (1.0 - keep), red * 255.0 * (1.0 - keep) };
        for (int y = 0; y < height; y++)
        {
            int row = y * data.Stride;
            for (int x = 0; x < width; x++)
            {
                int i = row + x * 4;
                for (int c = 0; c < 3; c++)
                {
                    pixels[i + c] = (byte)Math.Max(0, Math.Min(255, Math.Round(pixels[i + c] * keep + color[c])));
                }
            }
        }
        Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
        result.UnlockBits(data);
        return result;
    }
}
}
