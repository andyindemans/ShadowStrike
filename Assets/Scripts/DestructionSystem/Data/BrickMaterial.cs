using UnityEngine;

[CreateAssetMenu(fileName = "BrickMaterial", menuName = "ShadowStrike/Destruction/Brick Material")]
public class BrickMaterial : ScriptableObject
{
    //Structure #==================#
    public float brickHealth = 120f;                 // explosion damage that breaks a brick out
    public float concreteStrength = 1.6f;            // health multiplier of lintels and sills
    [Range(0f, 1f)] public float looseRatio = 0.68f; // share of the health from which a brick is knocked loose
    [Range(0f, 1f)] public float damageJitter = 0.25f;
    public float crushRatio = 1.5f;                  // damage / health from which a brick turns to rubble and dust
    public float snapRatio = 1.3f;                   // bricks broken with at most this ratio can snap in half
    [Range(0f, 1f)] public float snapChance = 0.35f;

    //Collapse #===================#
    public float settleDelay = 0.1f;                 // s from the blast until unsupported masonry starts to fall
    public float settleInterval = 0.06f;             // s per collapse step
    [Range(0.05f, 1f)] public float settleChance = 0.7f;   // per brick and step
    [Range(0f, 1f)] public float looseDropChance = 0.15f;
    public Vector2 looseDropTime = new Vector2(0.25f, 1.6f);   // s after the blast
    public float looseOffset = 0.02f;                // m a loose brick sticks out at most
    public float looseAngle = 7f;                    // degrees
    public float scorchScale = 1.05f;                // soot radius, in blast radii

    //Debris #=====================#
    public int debrisPoolSize = 480;
    public int maxLaunchesPerFrame = 24;
    [Range(1, 8)] public int maxClumpBricks = 6;
    public float launchSpeed = 6.5f;                 // m/s away from the explosion
    public float spreadSpeed = 2.5f;                 // m/s along the wall
    public float launchScatter = 1.2f;               // m/s random
    public float launchSpin = 9f;                    // rad/s
    public float brickDensity = 1900f;               // kg/m^3
    public float concreteDensity = 2300f;
    public int maxFragmentsPerBlast = 28;
    public Vector2 fragmentSizeRange = new Vector2(0.025f, 0.075f);   // m

    //Dust #=======================#
    public Material dustMaterial;
    public Color dustColor = new Color(0.66f, 0.5f, 0.42f, 0.7f);
    public int dustPerBlast = 120;
    public int dustPerFall = 2;                      // per falling clump
    public float dustSpeed = 4.5f;                   // m/s
    public Vector2 dustSizeRange = new Vector2(0.4f, 1.2f);
    public Vector2 dustLifetimeRange = new Vector2(1.8f, 4.2f);
    public Color gritColor = new Color(0.55f, 0.3f, 0.22f, 1f);
    public int gritPerBlast = 140;
    public float gritSpeed = 7f;                     // m/s
    public Vector2 gritSizeRange = new Vector2(0.006f, 0.02f);
}
