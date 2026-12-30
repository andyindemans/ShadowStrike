using UnityEngine;

// Damage texture of one panel, read by the ShadowStrike/Drywall shader. DrywallMaskPainter paints into a CPU
// buffer; the buffer is uploaded at most once per frame.
public sealed class DrywallDamageMask
{
    public readonly Texture2D Texture;

    private readonly DrywallMaskPainter painter;
    private bool dirty;

    public DrywallDamageMask(Vector2 sizeMeters, float texelsPerMeter, int maxSize)
    {
        int width = Mathf.Clamp(Mathf.CeilToInt(sizeMeters.x * texelsPerMeter), 4, Mathf.Max(4, maxSize));
        int height = Mathf.Clamp(Mathf.CeilToInt(sizeMeters.y * texelsPerMeter), 4, Mathf.Max(4, maxSize));
        painter = new DrywallMaskPainter(width, height, width / sizeMeters.x, height / sizeMeters.y);

        Texture = new Texture2D(width, height, TextureFormat.RGBA32, false, true)
        {
            name = "DrywallDamageMask",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
        };
        Texture.SetPixelData(painter.Pixels, 0);
        Texture.Apply(false, false);
    }

    public Vector4 TexelSize => new Vector4(1f / painter.Width, 1f / painter.Height, painter.Width, painter.Height);

    // See DrywallMaskPainter.StampDisc; center in metres from the panel's bottom-left
    public void StampDisc(DrywallMaskChannel channel, Vector2 center, float radius, float falloff, float irregularity)
    {
        painter.StampDisc(channel, center.x, center.y, radius, falloff, irregularity);
        dirty = true;
    }

    // Sets one channel to full over a cell (metres from the panel's bottom-left)
    public void FillCell(DrywallMaskChannel channel, Vector2 min, Vector2 max)
    {
        painter.FillRect(channel, min.x, min.y, max.x, max.y);
        dirty = true;
    }

    public void ApplyIfDirty()
    {
        if (!dirty) return;
        Texture.SetPixelData(painter.Pixels, 0);
        Texture.Apply(false, false);
        dirty = false;
    }

    public void Dispose()
    {
        Object.Destroy(Texture);
    }
}
