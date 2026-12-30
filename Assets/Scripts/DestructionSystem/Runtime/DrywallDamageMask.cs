using UnityEngine;

public enum DrywallMaskChannel
{
    Hole,           // R: bullet holes through the sheet
    FrontSpall,     // G: crater on the front (-z) face
    BackSpall,      // B: crater on the back (+z) face
    Removed,        // A: broken cells
}

// Damage texture of one panel, read by the ShadowStrike/Drywall shader. Texel (0, 0) is the panel's bottom-left
// corner. Stamps are written on the CPU and uploaded at most once per frame.
public sealed class DrywallDamageMask
{
    public readonly Texture2D Texture;

    private readonly int width;
    private readonly int height;
    private readonly float texelsPerMeterX;
    private readonly float texelsPerMeterY;
    private bool dirty;

    public DrywallDamageMask(Vector2 sizeMeters, float texelsPerMeter, int maxSize)
    {
        width = Mathf.Clamp(Mathf.CeilToInt(sizeMeters.x * texelsPerMeter), 4, Mathf.Max(4, maxSize));
        height = Mathf.Clamp(Mathf.CeilToInt(sizeMeters.y * texelsPerMeter), 4, Mathf.Max(4, maxSize));
        texelsPerMeterX = width / sizeMeters.x;
        texelsPerMeterY = height / sizeMeters.y;

        Texture = new Texture2D(width, height, TextureFormat.RGBA32, false, true)
        {
            name = "DrywallDamageMask",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
        };

        var pixels = Texture.GetPixelData<Color32>(0);
        for (int i = 0; i < pixels.Length; i++) pixels[i] = default;
        Texture.Apply(false, false);
    }

    public Vector4 TexelSize => new Vector4(1f / width, 1f / height, width, height);

    // Raises one channel to a disc whose 0.5 contour sits at radius (m) from center (m from the bottom-left),
    // ramping over falloff (m) across the contour, with an outline that wobbles by up to irregularity * radius.
    public void StampDisc(DrywallMaskChannel channel, Vector2 center, float radius, float falloff, float irregularity)
    {
        falloff = Mathf.Max(falloff, 1.5f / Mathf.Min(texelsPerMeterX, texelsPerMeterY));
        float reach = radius * (1f + irregularity) + falloff * 0.5f;

        int x0 = Mathf.Max(0, Mathf.FloorToInt((center.x - reach) * texelsPerMeterX - 0.5f));
        int x1 = Mathf.Min(width - 1, Mathf.CeilToInt((center.x + reach) * texelsPerMeterX - 0.5f));
        int y0 = Mathf.Max(0, Mathf.FloorToInt((center.y - reach) * texelsPerMeterY - 0.5f));
        int y1 = Mathf.Min(height - 1, Mathf.CeilToInt((center.y + reach) * texelsPerMeterY - 0.5f));
        if (x0 > x1 || y0 > y1) return;

        float phase1 = Random.value * Mathf.PI * 2f;
        float phase2 = Random.value * Mathf.PI * 2f;
        float phase3 = Random.value * Mathf.PI * 2f;

        var pixels = Texture.GetPixelData<Color32>(0);
        for (int y = y0; y <= y1; y++)
        {
            float dy = (y + 0.5f) / texelsPerMeterY - center.y;
            for (int x = x0; x <= x1; x++)
            {
                float dx = (x + 0.5f) / texelsPerMeterX - center.x;
                float distance = Mathf.Sqrt(dx * dx + dy * dy);

                float outline = radius;
                if (irregularity > 0f && distance > 1e-5f)
                {
                    float angle = Mathf.Atan2(dy, dx);
                    outline *= 1f + irregularity * (0.5f * Mathf.Sin(3f * angle + phase1)
                                                  + 0.3f * Mathf.Sin(5f * angle + phase2)
                                                  + 0.2f * Mathf.Sin(8f * angle + phase3));
                }

                float value = Mathf.Clamp01(0.5f + (outline - distance) / falloff);
                if (value <= 0f) continue;

                int i = y * width + x;
                pixels[i] = Raise(pixels[i], channel, (byte)(value * 255f + 0.5f));
            }
        }
        dirty = true;
    }

    public void ApplyIfDirty()
    {
        if (!dirty) return;
        Texture.Apply(false, false);
        dirty = false;
    }

    public void Dispose()
    {
        Object.Destroy(Texture);
    }

    private static Color32 Raise(Color32 pixel, DrywallMaskChannel channel, byte value)
    {
        switch (channel)
        {
            case DrywallMaskChannel.Hole: if (value > pixel.r) pixel.r = value; break;
            case DrywallMaskChannel.FrontSpall: if (value > pixel.g) pixel.g = value; break;
            case DrywallMaskChannel.BackSpall: if (value > pixel.b) pixel.b = value; break;
            default: if (value > pixel.a) pixel.a = value; break;
        }
        return pixel;
    }
}
