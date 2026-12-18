using System;
using System.Collections.Generic;

// Input and output are top-down BGRA rows. Matching ignores alpha, export preserves it.
internal sealed class ScrollStitch
{
    public const int MaxPixels = 32000000;
    public const int MaxHeight = 30000;

    private readonly int stride, rows, columns;
    private readonly List<byte[]> strips = new List<byte[]>();
    private byte[] last;
    private int[] previous;
    private int firstRow;

    public int Height { get; private set; }
    public int Count { get; private set; }
    public string Status { get; private set; }

    public ScrollStitch(int width, int height, byte[] first)
    {
        if (height < 1 || height > MaxHeight)
            throw new ArgumentOutOfRangeException("height", "截图高度超出限制");
        if (width < 1 || (long)width * height > MaxPixels)
            throw new ArgumentOutOfRangeException("width", "截图尺寸超出限制");
        stride = width * 4;
        if (first == null || first.Length != stride * height)
            throw new ArgumentException("首帧尺寸不符", "first");

        rows = height;
        columns = Math.Min(width, 64);
        last = (byte[])first.Clone();
        previous = Sample(last);
        Height = height;
        Count = 1;
        Status = "已截取首屏";
    }

    public bool Append(byte[] frame)
    {
        if (frame == null || frame.Length != last.Length)
            return Reject("截图尺寸不符");
        int[] current = Sample(frame);
        int top, bottom;
        int shift = FindShift(current, out top, out bottom);
        if (shift <= 0)
            return false;
        if (Height + shift > MaxHeight || (long)(Height + shift) * (stride / 4) > MaxPixels)
            return Reject("长图已达尺寸上限");

        // Keep the seam in the moving overlap without revisiting a committed strip.
        // The outgoing frame ends at or below its middle, the incoming starts at or above it.
        int cut = Math.Max(rows / 2 - shift, Math.Min(rows / 2, (top + bottom - shift) / 2));
        int bytes = (cut + shift - firstRow) * stride;
        byte[] strip = new byte[bytes];
        Buffer.BlockCopy(last, firstRow * stride, strip, 0, bytes);
        byte[] next = (byte[])frame.Clone();
        strips.Add(strip);
        firstRow = cut;
        last = next;
        previous = current;
        Height += shift;
        Count++;
        Status = "已拼接 " + Count + " 帧";
        return true;
    }

    public byte[] Export()
    {
        byte[] image = new byte[Height * stride];
        int offset = 0;
        foreach (byte[] strip in strips)
        {
            Buffer.BlockCopy(strip, 0, image, offset, strip.Length);
            offset += strip.Length;
        }
        Buffer.BlockCopy(last, firstRow * stride, image, offset, image.Length - offset);
        return image;
    }

    private bool Reject(string reason)
    {
        Status = reason;
        return false;
    }

    // Stagger positions inside each cell so a regular text grid cannot hide all the ink.
    private static int Probe(int index, int count, int size)
    {
        int inset = (index * 37 + 11) % 64;
        return (int)((index * 64L + inset) * size / (64 * count));
    }

    private int[] Sample(byte[] frame)
    {
        int[] pixels = new int[rows * columns];
        for (int x = 0; x < columns; x++)
        {
            int p = Probe(x, columns, stride / 4) * 4;
            for (int i = x; i < pixels.Length; i += columns, p += stride)
                pixels[i] = frame[p] | (frame[p + 1] << 8) | (frame[p + 2] << 16);
        }
        return pixels;
    }

    private int FindShift(int[] current, out int top, out int bottom)
    {
        int[] changes = new int[columns];
        top = rows / 4;
        bottom = rows - top;
        for (int y = 0; y < rows; y++)
        {
            int moved = 0;
            for (int x = 0, i = y * columns; x < columns; x++, i++)
            {
                if (previous[i] == current[i])
                    continue;
                changes[x]++;
                moved++;
            }
            // Ignore stationary headers and footers up to one quarter of the viewport.
            if (moved >= Math.Max(1, columns / 32))
            {
                top = Math.Min(top, y);
                bottom = Math.Max(bottom, y + 1);
            }
        }

        // Static sidebars can vary vertically, so exclude them from shifted comparisons.
        int[] active = new int[columns];
        int count = 0;
        for (int x = 0; x < columns; x++)
            if (changes[x] > rows / 300)
                active[count++] = x;
        if (count < Math.Max(1, columns / 10))
        {
            Status = "未检测到明显滚动";
            return 0;
        }

        int span = bottom - top;
        int minOverlap = Math.Max(4, (span + 5) / 6);
        int result = 0;
        int candidates = 0;
        for (int shift = 1; shift <= span - minOverlap; shift++)
        {
            int overlap = span - shift;
            if (overlap > 96 && !Matches(current, active, count, top, overlap, shift, 96))
                continue;
            // Highly repetitive surfaces must not trigger unbounded full-height rescans.
            if (overlap > 96 && ++candidates > 16)
            {
                Status = "画面相似，请缩小滚动距离";
                return 0;
            }
            if (!Matches(current, active, count, top, overlap, shift, overlap))
                continue;
            if (result != 0)
            {
                Status = "内容重复，无法确定滚动距离";
                return 0;
            }
            result = shift;
        }
        if (result == 0)
            Status = "未找到重叠，请往回滚一点";
        return result;
    }

    private bool Matches(int[] current, int[] active, int count, int top, int overlap, int shift, int probes)
    {
        int hits = 0, misses = 0, edges = 0;
        for (int p = 0; p < probes; p++)
        {
            int row = top + Probe(p, probes, overlap);
            int a = row * columns;
            int b = a + shift * columns;
            bool edge = false;
            for (int i = 0; i < count; i++)
            {
                int x = active[i];
                int color = current[a + x];
                if (previous[b + x] != color)
                {
                    misses++;
                    continue;
                }
                // Unchanged background alone provides no evidence for a displacement.
                if (previous[a + x] == color && current[b + x] == color)
                    continue;
                hits++;
                if (row > top && current[a + x - columns] != color &&
                    current[a + x - columns] == previous[b + x - columns])
                    edge = true;
            }
            if (edge)
                edges++;
            if (misses * 8 > count * probes)
                return false;
        }
        return hits >= Math.Max(3, count * probes / 80) && edges >= 2 && misses * 7 <= hits;
    }
}
