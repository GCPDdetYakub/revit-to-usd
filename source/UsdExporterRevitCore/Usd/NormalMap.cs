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
// Revit accepts height maps as bump images, USD and MDL need normal maps.
internal static class NormalMap
{
    private static readonly Dictionary<string, bool> heightFiles = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

    // planned normal map -> height map and its depth, as a part of the size of the image
    private static readonly Dictionary<string, (string File, double DepthX, double DepthY)> planned = new Dictionary<string, (string, double, double)>();

    public static void Initialize()
    {
        heightFiles.Clear();
        planned.Clear();
    }

    // A tangent space normal map is blue, a height map is not.
    public static bool IsHeight(string file)
    {
        if (!heightFiles.TryGetValue(file, out bool isHeight))
        {
            try
            {
                using (Bitmap image = new Bitmap(file))
                using (Bitmap small = new Bitmap(image, new Size(32, 32)))
                {
                    double red = 0, green = 0, blue = 0;
                    for (int y = 0; y < 32; y++)
                    {
                        for (int x = 0; x < 32; x++)
                        {
                            Color c = small.GetPixel(x, y);
                            red += c.R / 1024.0;
                            green += c.G / 1024.0;
                            blue += c.B / 1024.0;
                        }
                    }
                    isHeight = blue - Math.Max(red, green) < 40;
                }
            }
            catch (Exception e)
            {
                usd.exporter.revit.log.warning($"Cannot read the bump image \"{file}\", it is exported as it is: {e.Message}");
                isHeight = false;
            }
            heightFiles[file] = isHeight;
        }
        return isHeight;
    }

    // Path of the normal map of a height map; it is created when the textures are copied (only for the materials in use).
    public static string Plan(string file, double depthX, double depthY)
    {
        foreach (var p in planned)
        {
            if (p.Value == (file, depthX, depthY))
            {
                return p.Key;
            }
        }
        string path = ExportManager.OvTempFolder.Replace("\\", "/") + $"/normal_{planned.Count}.png";
        planned.Add(path, (file, depthX, depthY));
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
            {
                create(image, source.DepthX, source.DepthY).Save(path, ImageFormat.Png);
            }
        }
        catch (Exception e)
        {
            usd.exporter.revit.log.warning($"Cannot create a normal map from \"{source.File}\": {e.Message}");
        }
    }

    private static Bitmap create(Bitmap image, double depthX, double depthY)
    {
        int width = image.Width;
        int height = image.Height;
        byte[] pixels = new byte[0];
        BitmapData data = image.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        int stride = data.Stride;
        try
        {
            pixels = new byte[stride * height];
            Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
        }
        finally
        {
            image.UnlockBits(data);
        }

        // images are tiled: the neighbors of the border pixels are on the other side
        double h(int x, int y)
        {
            int i = ((y + height) % height) * stride + ((x + width) % width) * 3;
            return (pixels[i] * 0.114 + pixels[i + 1] * 0.587 + pixels[i + 2] * 0.299) / 255.0;
        }

        byte[] result = new byte[stride * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                // Sobel; the rows of an image go down and the V coordinate goes up
                double du = (h(x + 1, y - 1) + 2 * h(x + 1, y) + h(x + 1, y + 1) - h(x - 1, y - 1) - 2 * h(x - 1, y) - h(x - 1, y + 1)) / 8;
                double dv = (h(x - 1, y - 1) + 2 * h(x, y - 1) + h(x + 1, y - 1) - h(x - 1, y + 1) - 2 * h(x, y + 1) - h(x + 1, y + 1)) / 8;
                double nx = -du * depthX * width;
                double ny = -dv * depthY * height;
                double length = Math.Sqrt(nx * nx + ny * ny + 1);
                int i = y * stride + x * 3;
                result[i] = toByte(1 / length);
                result[i + 1] = toByte(ny / length);
                result[i + 2] = toByte(nx / length);
            }
        }

        Bitmap normals = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        BitmapData target = normals.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
        Marshal.Copy(result, 0, target.Scan0, result.Length);
        normals.UnlockBits(target);
        return normals;
    }

    private static byte toByte(double value)
    {
        return (byte)Math.Round((value * 0.5 + 0.5) * 255);
    }
}
}
