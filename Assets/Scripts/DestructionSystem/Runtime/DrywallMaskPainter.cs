using System;

public enum DrywallMaskChannel
{
    Hole,           // R: bullet holes through the sheet
    FrontSpall,     // G: crater on the front (-z) face
    BackSpall,      // B: crater on the back (+z) face
    Removed,        // A: broken cells
}

// CPU side of a panel's damage mask: an RGBA byte buffer, texel (0, 0) at the panel's bottom-left corner.
// Plain C# so it runs and can be measured without the engine; DrywallDamageMask uploads it.
public sealed class DrywallMaskPainter
{
    private const float TwoPi = (float)(Math.PI * 2.0);

    public readonly int Width;
    public readonly int Height;
    public readonly byte[] Pixels;

    private readonly float texelsPerMeterX;
    private readonly float texelsPerMeterY;
    private readonly Random random = new Random();

    public DrywallMaskPainter(int width, int height, float texelsPerMeterX, float texelsPerMeterY)
    {
        Width = width;
        Height = height;
        this.texelsPerMeterX = texelsPerMeterX;
        this.texelsPerMeterY = texelsPerMeterY;
        Pixels = new byte[width * height * 4];
    }

    // Raises one channel to a disc whose 0.5 contour sits at radius (m) from (centerX, centerY) (m from the
    // bottom-left), ramping over falloff (m) across the contour, with an outline that wobbles by up to
    // irregularity * radius (three harmonics at random phases).
    public void StampDisc(DrywallMaskChannel channel, float centerX, float centerY, float radius, float falloff, float irregularity)
    {
        falloff = Math.Max(falloff, 1.5f / Math.Min(texelsPerMeterX, texelsPerMeterY));
        float reach = radius * (1f + irregularity) + falloff * 0.5f;
        float reachSquared = reach * reach;

        int x0 = Math.Max(0, (int)Math.Floor((centerX - reach) * texelsPerMeterX - 0.5f));
        int x1 = Math.Min(Width - 1, (int)Math.Ceiling((centerX + reach) * texelsPerMeterX - 0.5f));
        int y0 = Math.Max(0, (int)Math.Floor((centerY - reach) * texelsPerMeterY - 0.5f));
        int y1 = Math.Min(Height - 1, (int)Math.Ceiling((centerY + reach) * texelsPerMeterY - 0.5f));
        if (x0 > x1 || y0 > y1) return;

        var wobble = new Wobble(NextPhase(), NextPhase(), NextPhase());
        int offset = (int)channel;

        for (int y = y0; y <= y1; y++)
        {
            float dy = (y + 0.5f) / texelsPerMeterY - centerY;
            float dySquared = dy * dy;
            int row = y * Width;
            for (int x = x0; x <= x1; x++)
            {
                float dx = (x + 0.5f) / texelsPerMeterX - centerX;
                float distanceSquared = dx * dx + dySquared;
                if (distanceSquared > reachSquared) continue;

                float distance = (float)Math.Sqrt(distanceSquared);
                float outline = radius;
                if (irregularity > 0f && distance > 1e-5f)
                {
                    outline *= 1f + irregularity * wobble.At(dx / distance, dy / distance);
                }

                float value = 0.5f + (outline - distance) / falloff;
                if (value <= 0f) continue;
                if (value > 1f) value = 1f;

                int i = (row + x) * 4 + offset;
                byte stamped = (byte)(value * 255f + 0.5f);
                if (stamped > Pixels[i]) Pixels[i] = stamped;
            }
        }
    }

    // Sets one channel to full over a rectangle (m from the bottom-left), padded by a texel on each side
    public void FillRect(DrywallMaskChannel channel, float minX, float minY, float maxX, float maxY)
    {
        int x0 = Math.Max(0, (int)Math.Floor(minX * texelsPerMeterX) - 1);
        int x1 = Math.Min(Width - 1, (int)Math.Ceiling(maxX * texelsPerMeterX));
        int y0 = Math.Max(0, (int)Math.Floor(minY * texelsPerMeterY) - 1);
        int y1 = Math.Min(Height - 1, (int)Math.Ceiling(maxY * texelsPerMeterY));
        int offset = (int)channel;

        for (int y = y0; y <= y1; y++)
        {
            int row = y * Width;
            for (int x = x0; x <= x1; x++) Pixels[(row + x) * 4 + offset] = 255;
        }
    }

    private float NextPhase() => (float)random.NextDouble() * TwoPi;

    // 0.5 sin(3a + p1) + 0.3 sin(5a + p2) + 0.2 sin(8a + p3) for a direction (cos a, sin a),
    // with the multiples of a built from complex powers instead of trigonometry per texel
    private readonly struct Wobble
    {
        private readonly float cos1, sin1, cos2, sin2, cos3, sin3;

        public Wobble(float phase1, float phase2, float phase3)
        {
            cos1 = (float)Math.Cos(phase1);
            sin1 = (float)Math.Sin(phase1);
            cos2 = (float)Math.Cos(phase2);
            sin2 = (float)Math.Sin(phase2);
            cos3 = (float)Math.Cos(phase3);
            sin3 = (float)Math.Sin(phase3);
        }

        public float At(float c, float s)
        {
            float c2 = c * c - s * s, s2 = 2f * c * s;
            float c3 = c2 * c - s2 * s, s3 = s2 * c + c2 * s;
            float c4 = c2 * c2 - s2 * s2, s4 = 2f * c2 * s2;
            float c5 = c3 * c2 - s3 * s2, s5 = s3 * c2 + c3 * s2;
            float c8 = c4 * c4 - s4 * s4, s8 = 2f * c4 * s4;
            return 0.5f * (s3 * cos1 + c3 * sin1) + 0.3f * (s5 * cos2 + c5 * sin2) + 0.2f * (s8 * cos3 + c8 * sin3);
        }
    }
}
