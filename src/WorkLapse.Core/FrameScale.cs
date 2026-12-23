namespace WorkLapse.Core;

/// <summary>Makes a frame smaller, one row at a time, by averaging the pixels each new one covers.</summary>
public static unsafe class FrameScale
{
    /// <summary>Same shape, even dimensions, never larger than the original.</summary>
    public static (int Width, int Height) Fit(int width, int height, int maxHeight) =>
        maxHeight <= 0 || height <= maxHeight ? (width, height) : (Math.Max(2, (int)Math.Round((double)width * maxHeight / height) & ~1), maxHeight & ~1);

    /// <summary>Writes row y of the smaller image as BGR. Sums is working space of width * 3.</summary>
    public static void Row(byte* bgrx, int width, int height, int stride, int newWidth, int newHeight, int y, byte* bgr, float[] sums)
    {
        Array.Clear(sums);
        double top = (double)y * height / newHeight, bottom = (double)(y + 1) * height / newHeight;
        for (int sy = (int)top; sy < height && sy < bottom; sy++)
        {
            float weight = (float)(Math.Min(bottom, sy + 1) - Math.Max(top, sy));
            byte* p = bgrx + (long)sy * stride;
            for (int i = 0; i < sums.Length; i += 3, p += 4)
            {
                sums[i] += p[0] * weight; sums[i + 1] += p[1] * weight; sums[i + 2] += p[2] * weight;
            }
        }
        float area = (float)((bottom - top) * width / newWidth);
        for (int x = 0; x < newWidth; x++, bgr += 3)
        {
            double left = (double)x * width / newWidth, right = (double)(x + 1) * width / newWidth;
            float b = 0, g = 0, r = 0;
            for (int sx = (int)left; sx < width && sx < right; sx++)
            {
                float weight = (float)(Math.Min(right, sx + 1) - Math.Max(left, sx));
                b += sums[sx * 3] * weight; g += sums[sx * 3 + 1] * weight; r += sums[sx * 3 + 2] * weight;
            }
            bgr[0] = (byte)(b / area + 0.5f); bgr[1] = (byte)(g / area + 0.5f); bgr[2] = (byte)(r / area + 0.5f);
        }
    }
}
