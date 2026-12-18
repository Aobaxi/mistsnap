using System;

internal static class StitchTests
{
    public static void Run()
    {
        const int width = 141, height = 120;
        byte[] first = Frame(width, height, 0);
        ScrollStitch page = new ScrollStitch(width, height, first);
        first[0] ^= 1;
        Check(page.Count == 1 && page.Height == height, "Initial dimensions");
        Equal(Frame(width, height, 0), page.Export(), width, 0);
        Check(page.Append(Frame(width, height, 32)), "First scroll");
        byte[] before = page.Export();
        Check(!page.Append(Frame(width, height, 32)), "Duplicate");
        Check(!page.Append(Frame(width, height, 1)), "Upward scroll");
        Check(!page.Append(Frame(width, height, 164)), "Disjoint frames");
        Check(!page.Append(Frame(width, height, 143)), "Insufficient overlap");
        Check(!page.Append(null) && !page.Append(new byte[2]), "Invalid input");
        Check(page.Height == height + 32 && page.Count == 2, "Rejected frame changed state");
        Equal(before, page.Export(), width, 0);
        byte[] next = Frame(width, height, 51);
        Check(page.Append(next), "Resume after rejection");
        next[next.Length - 1] ^= 1;
        Equal(Frame(width, height + 51, 0), page.Export(), width, 0);

        // The side panel is fixed in the viewport, not a part of the moving document.
        const int left = 38, header = 16, footer = 10;
        page = new ScrollStitch(width, height, Frame(width, height, 0, left, header, footer));
        int origin = 0;
        foreach (int step in new int[] { 1, 31, 70, 4, 29, 47 })
        {
            origin += step;
            Check(page.Append(Frame(width, height, origin, left, header, footer)), "Fixed panels");
            Check(page.Height == height + origin, "Wrong displacement");
            Equal(Frame(width, page.Height, 0, left, header, footer), page.Export(), width, left);
        }
        Check(page.Count == 7, "Frame count");

        page = new ScrollStitch(width, height, Frame(width, height, 0, 0, 0, 0, 12));
        Check(!page.Append(Frame(width, height, 5, 0, 0, 0, 12)), "Ambiguous periodic pattern");
        Check(page.Count == 1 && page.Height == height, "Ambiguous frame changed state");

        // Equal blank bands on different pages must not imply overlap.
        byte[] a = Frame(width, height, 0), b = Frame(width, height, 300);
        Array.Clear(a, a.Length - 20 * width * 4, 20 * width * 4);
        Array.Clear(b, 0, 20 * width * 4);
        Check(!new ScrollStitch(width, height, a).Append(b), "Blank seam");

        // Regular glyph spacing can line up with the gaps in a uniform sampling grid.
        const int w = 256, h = 400, stepY = 32;
        byte[] text = Frame(w, h + stepY, 0);
        for (int y = 0; y < h + stepY; y++)
            for (int x = 0; x < w; x++)
                if (x % 4 >= 2 || y % 8 >= 5)
                    Array.Clear(text, (y * w + x) * 4, 3);
        a = new byte[w * h * 4];
        b = new byte[a.Length];
        Buffer.BlockCopy(text, 0, a, 0, a.Length);
        Buffer.BlockCopy(text, stepY * w * 4, b, 0, b.Length);
        page = new ScrollStitch(w, h, a);
        Check(page.Append(b), "Text grid");
        Equal(text, page.Export(), w, 0);

        int limit = ScrollStitch.MaxHeight;
        page = new ScrollStitch(1, limit, Frame(1, limit, 0));
        Check(!page.Append(Frame(1, limit, 10)) && page.Height == limit, "Height cap");
        bool tooLarge = false;
        try
        {
            new ScrollStitch(ScrollStitch.MaxPixels, 2, new byte[0]);
        }
        catch (ArgumentOutOfRangeException)
        {
            tooLarge = true;
        }
        Check(tooLarge, "Pixel cap");
    }

    private static byte[] Frame(int width, int height, int origin, int left = 0, int header = 0,
                                int footer = 0, int period = 0)
    {
        byte[] data = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int row = y + origin;
                if (period != 0)
                    row %= period;
                if (x < left || y < header)
                    row = -1 - y;
                if (y >= height - footer)
                    row = y - height - 100;
                int i = (y * width + x) * 4;
                data[i] = (byte)(row & 255);
                data[i + 1] = (byte)((row >> 8) & 255);
                data[i + 2] = (byte)(x & 255);
                data[i + 3] = (byte)((x ^ row) & 255);
            }
        }
        return data;
    }

    private static void Equal(byte[] expected, byte[] actual, int width, int skipLeft)
    {
        Check(expected.Length == actual.Length, "Export size");
        for (int i = 0; i < expected.Length; i++)
            if ((i / 4) % width >= skipLeft && actual[i] != expected[i])
                throw new InvalidOperationException("Stitch mismatch at byte " + i);
    }

    private static void Check(bool success, string name)
    {
        if (!success)
            throw new InvalidOperationException("ScrollStitch: " + name);
    }
}
