using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HoneyBearFollower
{
    internal sealed class PetArt
    {
        private const int TileWidth = 192;
        private const int TileHeight = 208;
        private readonly int[][] idle = new int[7][];
        private readonly int[][] gaze = new int[16][];
        private readonly List<int[]> actions = new List<int[]>();
        private readonly int[] unsafePixels = new int[(TileWidth + 1) * (TileHeight + 1)];
        private int width, height;
        internal readonly List<Probe> Probes = new List<Probe>();
        internal readonly List<Native.Rect> SamplePatches = new List<Native.Rect>();
        internal readonly CroppedBitmap[] Look = new CroppedBitmap[16];

        internal PetArt(string path)
        {
            BitmapSource image;
            using (var stream = File.OpenRead(path))
            {
                image = new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
            }
            if (image.PixelWidth != 1536 || image.PixelHeight != 2288) throw new InvalidDataException("Expected a 16-direction pet atlas.");
            var atlas = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
            atlas.Freeze();

            for (int index = 0; index < idle.Length; index++)
            {
                var frame = new CroppedBitmap(atlas, new Int32Rect(index * TileWidth, 0, TileWidth, TileHeight));
                idle[index] = ReadPixels(frame);
            }
            for (int index = 0; index < Look.Length; index++)
            {
                int row = 9 + index / 8;
                int column = index % 8;
                Look[index] = new CroppedBitmap(atlas, new Int32Rect(column * TileWidth, row * TileHeight, TileWidth, TileHeight));
                Look[index].Freeze();
                gaze[index] = ReadPixels(Look[index]);
            }
            int[] counts = { 7, 8, 8, 4, 5, 8, 6, 6, 6 };
            for (int row = 1; row < counts.Length; row++)
            {
                for (int column = 0; column < counts[row]; column++)
                {
                    var frame = new CroppedBitmap(atlas,
                        new Int32Rect(column * TileWidth, row * TileHeight, TileWidth, TileHeight));
                    actions.Add(ReadPixels(frame));
                }
            }
            actions.AddRange(gaze);

            for (int y = 0; y < TileHeight; y++)
            {
                int rowTotal = 0;
                for (int x = 0; x < TileWidth; x++)
                {
                    int pixel = y * TileWidth + x;
                    if (!OpaqueInEveryFrame(pixel)) rowTotal++;
                    int cell = (y + 1) * (TileWidth + 1) + x + 1;
                    unsafePixels[cell] = unsafePixels[cell - TileWidth - 1] + rowTotal;
                }
            }
        }

        internal void SetSize(int newWidth, int newHeight)
        {
            if (width == newWidth && height == newHeight) return;
            width = newWidth;
            height = newHeight;
            Probes.Clear();
            SamplePatches.Clear();

            int step = Math.Max(5, width / 18);
            for (int y = step; y < height - step; y += step)
            {
                for (int x = step; x < width - step; x += step)
                {
                    int tileX = x * TileWidth / width;
                    int tileY = y * TileHeight / height;
                    int marginX = 4 * TileWidth / width + 2;
                    int marginY = 4 * TileHeight / height + 2;
                    if (!SafePatch(tileX - marginX, tileY - marginY, tileX + marginX, tileY + marginY)) continue;
                    double sampleX = (x + 0.5) * TileWidth / width - 0.5;
                    double sampleY = (y + 0.5) * TileHeight / height - 0.5;
                    var sample = new Probe { X = x, Y = y, Colors = new int[7 + actions.Count] };
                    for (int frame = 0; frame < idle.Length; frame++)
                    {
                        sample.Colors[frame] = Sample(idle[frame], sampleX, sampleY);
                    }
                    for (int frame = 0; frame < actions.Count; frame++)
                    {
                        sample.Colors[idle.Length + frame] = Sample(actions[frame], sampleX, sampleY);
                    }
                    Probes.Add(sample);
                    SamplePatches.Add(new Native.Rect(x - 1, y - 1, x + 2, y + 2));
                }
            }
            if (Probes.Count < 8) throw new InvalidDataException("Insufficient overlap between the bear's poses.");
        }

        private bool SafePatch(int left, int top, int right, int bottom)
        {
            if (left < 0 || top < 0 || right > TileWidth || bottom > TileHeight) return false;
            int stride = TileWidth + 1;
            int number = unsafePixels[bottom * stride + right] - unsafePixels[bottom * stride + left] -
                unsafePixels[top * stride + right] + unsafePixels[top * stride + left];
            return number == 0;
        }

        private bool OpaqueInEveryFrame(int pixel)
        {
            foreach (int[] frame in idle)
            {
                if ((uint)frame[pixel] >> 24 < 252) return false;
            }
            foreach (int[] frame in gaze)
            {
                if ((uint)frame[pixel] >> 24 < 252) return false;
            }
            return true;
        }

        private static int[] ReadPixels(BitmapSource bitmap)
        {
            var pixels = new int[TileWidth * TileHeight];
            bitmap.CopyPixels(pixels, TileWidth * 4, 0);
            return pixels;
        }

        private static int Sample(int[] pixels, double x, double y)
        {
            int left = (int)x;
            int top = (int)y;
            int corner = top * TileWidth + left;
            double rightWeight = x - left;
            double bottomWeight = y - top;
            int color = 0;
            for (int bit = 0; bit <= 16; bit += 8)
            {
                double upper = ((pixels[corner] >> bit) & 255) * (1 - rightWeight) +
                    ((pixels[corner + 1] >> bit) & 255) * rightWeight;
                double lower = ((pixels[corner + TileWidth] >> bit) & 255) * (1 - rightWeight) +
                    ((pixels[corner + TileWidth + 1] >> bit) & 255) * rightWeight;
                color |= (int)Math.Round(upper * (1 - bottomWeight) + lower * bottomWeight) << bit;
            }
            return color;
        }

        internal struct Probe
        {
            internal int X, Y;
            internal int[] Colors;
        }
    }
}
