using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace AlphaStrike.Tools
{
    public static class PatternTileResampler
    {
        private sealed class Axis
        {
            internal readonly int[,] Index;
            internal readonly float[,] Weight;
            internal readonly float[] Fraction;

            internal Axis(int source, int target)
            {
                Index = new int[target, 4];
                Weight = new float[target, 4];
                Fraction = new float[target];
                for (int i = 0; i < target; i++)
                {
                    double center = (i + .5) * source / target - .5;
                    int start = (int)Math.Floor(center);
                    Fraction[i] = (float)(center - start);
                    for (int tap = 0; tap < 4; tap++)
                    {
                        int coordinate = start - 1 + tap;
                        Index[i, tap] = ((coordinate % source) + source) % source;
                        double distance = Math.Abs(center - coordinate);
                        Weight[i, tap] = (float)(distance < 1
                            ? 1 + distance * distance * (1.5 * distance - 2.5)
                            : 2 + distance * (-4 + distance * (2.5 - .5 * distance)));
                    }
                }
            }
        }

        private static readonly float[] Linear = Enumerable.Range(0, 256).Select(value =>
        {
            double s = value / 255.0;
            return (float)(s <= .04045 ? s / 12.92 : Math.Pow((s + .055) / 1.055, 2.4));
        }).ToArray();

        private static readonly byte[] Srgb = Enumerable.Range(0, 8193).Select(value =>
        {
            double l = value / 8192.0;
            double s = l <= .0031308 ? l * 12.92 : 1.055 * Math.Pow(l, 1.0 / 2.4) - .055;
            return (byte)Math.Round(s * 255);
        }).ToArray();

        public static int Generate(string root, string collection, string output)
        {
            var files = Directory.EnumerateFiles(collection, "*", SearchOption.AllDirectories).Where(file =>
            {
                string extension = Path.GetExtension(file).ToLowerInvariant();
                return extension == ".jpg" || extension == ".jpeg" || extension == ".png";
            }).ToArray();
            if (files.Length == 0) throw new InvalidDataException("No selectable pattern originals were found.");
            Parallel.ForEach(files, new ParallelOptions { MaxDegreeOfParallelism = Math.Min(6, Environment.ProcessorCount) },
                file =>
                {
                    string relative = file.Substring(root.TrimEnd(Path.DirectorySeparatorChar).Length + 1) + ".png";
                    string model = Path.Combine(output, "Model", relative);
                    string preview = Path.Combine(output, "Preview", relative);
                    if (File.Exists(model) && File.Exists(preview)) return;
                    using (var source = new Bitmap(file))
                    using (var rgba = source.Clone(new Rectangle(0, 0, source.Width, source.Height), PixelFormat.Format32bppArgb))
                    {
                        var pixels = Decode(rgba);
                        if (!File.Exists(model)) Write(pixels, rgba.Width, rgba.Height, 512, model);
                        if (!File.Exists(preview)) Write(pixels, rgba.Width, rgba.Height, 144, preview);
                    }
                });
            return files.Length;
        }

        private static float[] Decode(Bitmap bitmap)
        {
            var pixels = new float[bitmap.Width * bitmap.Height * 4];
            var row = new byte[bitmap.Width * 4];
            var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height),
                ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                for (int y = 0; y < bitmap.Height; y++)
                {
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, row.Length);
                    for (int x = 0; x < row.Length; x += 4)
                    {
                        int at = y * row.Length + x;
                        float alpha = row[x + 3] / 255f;
                        pixels[at] = Linear[row[x]] * alpha;
                        pixels[at + 1] = Linear[row[x + 1]] * alpha;
                        pixels[at + 2] = Linear[row[x + 2]] * alpha;
                        pixels[at + 3] = alpha;
                    }
                }
            }
            finally { bitmap.UnlockBits(data); }
            return pixels;
        }

        private static void Write(float[] pixels, int sourceWidth, int sourceHeight, int edge, string path)
        {
            int longest = Math.Max(sourceWidth, sourceHeight);
            int width = Math.Max(1, (int)Math.Round((double)edge * sourceWidth / longest));
            int height = Math.Max(1, (int)Math.Round((double)edge * sourceHeight / longest));
            var horizontal = new Axis(sourceWidth, width);
            var vertical = new Axis(sourceHeight, height);
            var columns = new float[width * sourceHeight * 4];
            for (int y = 0; y < sourceHeight; y++)
                for (int x = 0; x < width; x++)
                    for (int tap = 0; tap < 4; tap++)
                    {
                        int source = (y * sourceWidth + horizontal.Index[x, tap]) * 4;
                        int target = (y * width + x) * 4;
                        float weight = horizontal.Weight[x, tap];
                        for (int c = 0; c < 4; c++) columns[target + c] += pixels[source + c] * weight;
                    }

            using (var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb))
            {
                var row = new byte[width * 4];
                var result = new float[4];
                var data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                try
                {
                    for (int y = 0; y < height; y++)
                    {
                        int top = vertical.Index[y, 1] * sourceWidth * 4;
                        int bottom = vertical.Index[y, 2] * sourceWidth * 4;
                        float fy = vertical.Fraction[y];
                        for (int x = 0; x < width; x++)
                        {
                            int left = horizontal.Index[x, 1] * 4;
                            int right = horizontal.Index[x, 2] * 4;
                            float fx = horizontal.Fraction[x];
                            bool opaque = pixels[top + left + 3] == 1 && pixels[top + right + 3] == 1 &&
                                pixels[bottom + left + 3] == 1 && pixels[bottom + right + 3] == 1;
                            for (int c = 0; c < 4; c++)
                            {
                                float a = pixels[top + left + c], b = pixels[top + right + c];
                                float d = pixels[bottom + left + c], e = pixels[bottom + right + c];
                                float minimum = Math.Min(Math.Min(a, b), Math.Min(d, e));
                                float maximum = Math.Max(Math.Max(a, b), Math.Max(d, e));
                                float cubic = 0;
                                for (int tap = 0; tap < 4; tap++)
                                    cubic += columns[(vertical.Index[y, tap] * width + x) * 4 + c] * vertical.Weight[y, tap];
                                if (opaque && c < 3 && maximum - minimum > .15f)
                                {
                                    float topBlend = a + (b - a) * fx;
                                    float bottomBlend = d + (e - d) * fx;
                                    float bilinear = topBlend + (bottomBlend - topBlend) * fy;
                                    cubic += .45f * (cubic - bilinear);
                                }
                                result[c] = Math.Max(minimum, Math.Min(maximum, cubic));
                            }
                            float alpha = result[3];
                            float inverse = alpha > 0 ? 1 / alpha : 0;
                            for (int c = 0; c < 3; c++)
                            {
                                float value = Math.Max(0, Math.Min(1, result[c] * inverse));
                                row[4 * x + c] = Srgb[(int)(value * 8192 + .5)];
                            }
                            row[4 * x + 3] = (byte)(alpha * 255 + .5);
                        }
                        Marshal.Copy(row, 0, IntPtr.Add(data.Scan0, y * data.Stride), row.Length);
                    }
                }
                finally { bitmap.UnlockBits(data); }
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string staging = path + "." + Guid.NewGuid().ToString("N");
                try
                {
                    bitmap.Save(staging, ImageFormat.Png);
                    File.Move(staging, path);
                }
                finally { if (File.Exists(staging)) File.Delete(staging); }
            }
        }
    }
}
