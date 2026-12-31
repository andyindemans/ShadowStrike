using UnityEngine;

// Look of one ammo type's tracers. Embedded inline on AmmoType.
[System.Serializable]
public struct TracerProfile
{
    [ColorUsage(false)] public Color color;
    public float width;         // m
    public float length;        // m, bright streak behind the round
    public float speed;         // m/s, visual only; projectiles are followed at their real speed
    public float fadeTime;      // s, how long the faint line behind the round stays

    public static TracerProfile Default => new TracerProfile
    {
        color = new Color(1f, 0.6f, 0.2f),
        width = 0.025f,
        length = 4f,
        speed = 250f,
        fadeTime = 0.12f,
    };
}
