using UnityEngine;

[CreateAssetMenu(fileName = "DrywallMaterial", menuName = "ShadowStrike/Destruction/Drywall Material")]
public class DrywallMaterial : ScriptableObject
{
    //Structure #==================#
    public float cellSize = 0.08f;                   // m
    public float cellHealth = 40f;
    public float damageRadius = 0.05f;               // m, structural falloff at referenceDamage
    public float referenceDamage = 20f;              // damage that gets the radii below unscaled
    public float minDamageScale = 0.7f;
    public float maxDamageScale = 1.6f;
    [Range(0f, 1f)] public float penetrationDamageMultiplier = 0.8f;

    //Holes (m, at referenceDamage) #=#
    public float bulletHoleRadius = 0.006f;
    public float entrySpallRadius = 0.011f;
    public float exitSpallRadius = 0.032f;
    [Range(0f, 1f)] public float spallIrregularity = 0.45f;
    public float brokenCellHoleRadius = 0.85f;       // in cells; above 0.71 so the visible hole covers the cut collider
    public float brokenCellSpallRadius = 1.4f;       // in cells, crumbled gypsum ring around broken cells
    public float maskTexelsPerMeter = 96f;
    public int maxMaskSize = 1024;

    //Debris #=====================#
    public int chunkPoolSize = 160;
    public int maxChunksPerHit = 14;
    public int maxIslandChunks = 16;
    public int maxChunksPerBlast = 30;
    public Vector2 chunkSizeRange = new Vector2(0.5f, 1.1f);   // in cells
    public float maxChunkSize = 0.45f;               // m
    public float chunkSpeed = 3.5f;                  // m/s along the shot
    public float chunkScatter = 1.2f;                // m/s random
    public float chunkSpin = 15f;                    // rad/s
    public float gypsumDensity = 700f;               // kg/m^3

    //Dust #=======================#
    public Material dustMaterial;
    public Color dustColor = new Color(0.86f, 0.85f, 0.82f, 0.55f);
    public int exitDustPerHit = 10;
    public int entryDustPerHit = 4;
    public int dustPerBrokenCell = 3;
    public float dustSpeed = 3.5f;                   // m/s
    public Vector2 dustSizeRange = new Vector2(0.12f, 0.35f);
    public Vector2 dustLifetimeRange = new Vector2(1.2f, 2.6f);
    public Color gritColor = new Color(0.95f, 0.94f, 0.9f, 1f);
    public int gritPerHit = 8;
    public float gritSpeed = 4f;                     // m/s
    public Vector2 gritSizeRange = new Vector2(0.006f, 0.016f);
}
