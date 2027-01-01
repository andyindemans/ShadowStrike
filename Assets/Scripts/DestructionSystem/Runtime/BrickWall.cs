using System.Collections.Generic;
using UnityEngine;

// A brick wall that only explosions break (IBlastable): bricks near the blast are crushed or thrown out, the ones
// around are knocked loose, and masonry left without support comes down. Bullets stop at it without effect.
// Pivot at the bottom centre; the outer face looks down -z. Mesh and colliders are built from the fields below.
// Until the first explosion reaches it, a wall borrows both from the BrickWallShape of its measures.
[ExecuteAlways]
[RequireComponent(typeof(MeshRenderer))]
public class BrickWall : MonoBehaviour, IBlastable
{
    private const int MaxScorches = 8;
    private const float FallSpeed = 0.7f;            // m/s sideways, so falling bricks clear the wall

    //Refs #=======================#
    public BrickMaterial material;
    public PhysicsMaterial colliderMaterial;

    //Config #=====================#
    public float length = 4f;                        // m, in steps of 0.1
    public float height = 2.7f;                      // m, in courses of 0.0675
    public BrickOpening[] openings;
    public BrickEnd leftEnd;
    public BrickEnd rightEnd;
    public bool shiftedBond;                         // starts with a half brick; the walls of a corner need opposite bonds there

    //Runtime #====================#
    private static readonly List<BrickUnit> blown = new List<BrickUnit>();
    private static readonly List<BrickUnit> clump = new List<BrickUnit>();
    private static readonly List<int> loosened = new List<int>();
    private static readonly List<BrickRect> rects = new List<BrickRect>();

    private struct PendingDrop
    {
        public int unit;
        public float time;
    }

    private MeshFilter meshFilter;
    private MeshRenderer meshRenderer;
    private Material[] surfaces;
    private BrickWallShape shape;                    // while untouched in Play mode
    private Mesh mesh;                               // its own, once it is damaged (and for the editor preview)
    private BrickWallGrid grid;
    private BrickWallMesh wallMesh;
    private BrickFX fx;
    private readonly List<BoxCollider> colliders = new List<BoxCollider>();
    private readonly List<BrickScorch> scorches = new List<BrickScorch>();
    private readonly List<PendingDrop> drops = new List<PendingDrop>();
    private int seed;
    private Vector3 fallDirection;
    private float settleAt;
    private bool settling;
    private bool meshDirty;
    private bool structureDirty;

    private float Width => BrickWallGrid.ColumnsIn(length) * BrickWallGrid.CellWidth;
    private float Height => BrickWallGrid.RowsIn(height) * BrickWallGrid.CourseHeight;
    private Vector2 WallCorner => new Vector2(Width * -0.5f, 0f);

    private void OnEnable()
    {
        if (shape == null && grid == null) Build();
    }

    private void OnDestroy()
    {
        shape?.Release();
        shape = null;
        if (mesh == null) return;
        if (Application.isPlaying) Destroy(mesh);
        else DestroyImmediate(mesh);
    }

    private void OnValidate()
    {
        length = Mathf.Max(2, Mathf.Round(length / BrickWallGrid.CellWidth)) * BrickWallGrid.CellWidth;
        height = Mathf.Max(1, Mathf.Round(height / BrickWallGrid.CourseHeight)) * BrickWallGrid.CourseHeight;
        if (mesh != null && !Application.isPlaying) LayPreview();
    }

    private void Build()
    {
        meshRenderer = GetComponent<MeshRenderer>();
        surfaces = meshRenderer.sharedMaterials;
        if (!TryGetComponent(out meshFilter)) meshFilter = gameObject.AddComponent<MeshFilter>();

        if (Application.isPlaying)
        {
            if (material != null) fx = BrickFX.For(material);
            seed = BrickWallShape.SeedAt(transform.position, length);
            shape = BrickWallShape.Take(this, seed);
            meshFilter.sharedMesh = shape.Mesh;
            FitColliders(shape.Rects);
            return;
        }

        //The preview is rebuilt on load, so neither the filter nor the mesh is written into scenes and prefabs
        meshFilter.hideFlags = HideFlags.DontSave;
        mesh = new Mesh { name = "BrickWall", hideFlags = HideFlags.DontSave };
        meshFilter.sharedMesh = mesh;
        LayPreview();
    }

    private void LayPreview()
    {
        seed = BrickWallShape.SeedAt(transform.position, length);
        Lay();
        RebuildMesh();
    }

    private void Lay()
    {
        grid = LayGrid(seed);
        wallMesh = new BrickWallMesh(grid, leftEnd, rightEnd);
    }

    public BrickWallGrid LayGrid(int pattern) => new BrickWallGrid(length, height, openings, leftEnd, rightEnd, shiftedBond, pattern);

    // Lays the same bricks the shared mesh shows; the wall's own mesh replaces it once the next LateUpdate has filled it
    private void BecomeUnique()
    {
        if (grid != null) return;

        Lay();
        mesh = new Mesh { name = "BrickWall" };
        mesh.MarkDynamic();
        meshDirty = true;
    }

    // The blast sphere cuts the wall's mid-plane in a disc; damage falls off with distance to the plane and across the disc
    public void TakeBlast(Vector3 center, float radius, float damage, Transform source)
    {
        if (material == null || damage <= 0f || radius <= 0f || (grid != null && grid.StandingCount == 0)) return;

        Vector3 local = transform.InverseTransformPoint(center);
        float planeDistance = Mathf.Abs(local.z);
        if (planeDistance >= radius) return;

        float planeRadius = Mathf.Sqrt(radius * radius - planeDistance * planeDistance);
        Vector2 point = (Vector2)local - WallCorner;
        float outsideX = Mathf.Max(-point.x, point.x - Width, 0f);
        float outsideY = Mathf.Max(-point.y, point.y - Height, 0f);
        if (outsideX * outsideX + outsideY * outsideY >= planeRadius * planeRadius) return;

        BecomeUnique();
        enabled = true;
        float side = local.z < 0f ? -1f : 1f;
        Vector3 outward = transform.forward * -side;
        fallDirection = outward;

        var strength = new BrickStrength
        {
            health = Mathf.Max(material.brickHealth, 0.01f),
            concreteStrength = material.concreteStrength,
            looseRatio = material.looseRatio,
            jitter = material.damageJitter,
            snapRatio = material.snapRatio,
            snapChance = material.snapChance,
        };
        blown.Clear();
        loosened.Clear();
        grid.ApplyBlast(point.x, point.y, planeRadius, damage * (1f - planeDistance / radius), strength, -side, blown, loosened);

        if (scorches.Count == MaxScorches) scorches.RemoveAt(0);
        var scorch = new BrickScorch { point = point, radius = planeRadius * material.scorchScale, side = side };
        scorches.Add(scorch);
        Vector2 reach = Vector2.one * Mathf.Max(planeRadius, scorch.radius);
        wallMesh.MarkDirty(point - reach, point + reach);
        meshDirty = true;
        ScheduleDrops();

        if (blown.Count == 0) return;
        structureDirty = true;
        settling = true;
        settleAt = Time.time + material.settleDelay;

        CrushBricks(point, outward);
        ThrowBricks(point, planeRadius, outward);

        Vector3 face = WallPoint(new Vector2(Mathf.Clamp(point.x, 0f, Width), Mathf.Clamp(point.y, 0f, Height)));
        fx.EmitBlast(material, face, outward);
    }

    private void LateUpdate()
    {
        if (settling && Time.time >= settleAt) Settle();

        if (structureDirty)
        {
            structureDirty = false;
            RebuildColliders();
        }
        if (meshDirty)
        {
            meshDirty = false;
            RebuildMesh();
        }

        //Nothing left to do until the next blast. The editor preview must not untick the component in the scene.
        if (Application.isPlaying) enabled = settling;
    }

    private void ScheduleDrops()
    {
        for (int i = 0; i < loosened.Count; i++)
        {
            if (Random.value >= material.looseDropChance) continue;
            drops.Add(new PendingDrop { unit = loosened[i], time = Time.time + Random.Range(material.looseDropTime.x, material.looseDropTime.y) });
            settling = true;
        }
    }

    // One step takes the loose bricks that are due and two courses of what they and the hole left hanging
    private void Settle()
    {
        settleAt = Time.time + material.settleInterval;

        blown.Clear();
        for (int i = drops.Count - 1; i >= 0; i--)
        {
            if (drops[i].time > Time.time) continue;
            grid.Drop(drops[i].unit, blown);
            drops.RemoveAt(i);
        }

        bool unsupported = grid.Settle(material.settleChance, blown);
        if (unsupported) grid.Settle(material.settleChance, blown);
        settling = unsupported || drops.Count > 0;
        if (blown.Count == 0) return;

        structureDirty = true;
        meshDirty = true;
        for (int i = 0; i < blown.Count; i++) wallMesh.MarkDirty(blown[i]);

        while (blown.Count > 0)
        {
            grid.TakeClump(blown, Random.Range(1, material.maxClumpBricks + 1), clump);
            Vector3 sideways = fallDirection * (FallSpeed * Random.Range(-0.4f, 1f));
            Vector3 position = Launch(sideways + Random.insideUnitSphere * 0.25f, Random.insideUnitSphere * 1.5f);
            fx.EmitDust(material, position, Vector3.down, 0.9f, material.dustPerFall, 0.15f);
        }
    }

    private void CrushBricks(Vector2 point, Vector3 outward)
    {
        int crushed = 0;
        for (int i = 0; i < blown.Count; i++)
        {
            if (IsCrushed(blown[i])) crushed++;
        }
        if (crushed == 0) return;

        float perBrick = Mathf.Min(1.5f, (float)material.maxFragmentsPerBlast / crushed);
        for (int i = blown.Count - 1; i >= 0; i--)
        {
            if (!IsCrushed(blown[i])) continue;

            BrickUnit unit = blown[i];
            Vector2 center = UnitCenter(unit);
            for (float left = perBrick; left > 0f; left--)
            {
                if (Random.value > left) break;
                Vector3 velocity = LaunchVelocity(center - point, 1f, outward);
                fx.SpawnFragment(material, surfaces, WallPoint(center), Random.rotation, velocity * Random.Range(0.6f, 1.3f), Random.Range(0.5f, 0.9f));
            }
            blown[i] = blown[blown.Count - 1];
            blown.RemoveAt(blown.Count - 1);
        }
    }

    private bool IsCrushed(in BrickUnit unit) => !unit.IsConcrete && unit.damage >= material.crushRatio;

    private void ThrowBricks(Vector2 point, float planeRadius, Vector3 outward)
    {
        while (blown.Count > 0)
        {
            float power = Mathf.InverseLerp(1f, material.crushRatio, blown[blown.Count - 1].damage);
            int bricks = Mathf.RoundToInt(Mathf.Lerp(material.maxClumpBricks, 1f, power + Random.Range(-0.4f, 0.4f)));
            grid.TakeClump(blown, Mathf.Max(1, bricks), clump);

            Vector2 offset = UnitCenter(clump[0]) - point;
            Launch(LaunchVelocity(offset / planeRadius, power, outward), Random.onUnitSphere * (material.launchSpin * Random.Range(0.2f, 1f)));
        }
    }

    private Vector3 LaunchVelocity(Vector2 offset, float power, Vector3 outward)
    {
        Vector3 along = transform.right * offset.x + transform.up * offset.y;
        return outward * (material.launchSpeed * Mathf.Lerp(0.3f, 1f, power) * Random.Range(0.7f, 1.2f))
            + along * material.spreadSpeed
            + Random.insideUnitSphere * material.launchScatter;
    }

    // Hands the current clump to the debris pool and returns where it was
    private Vector3 Launch(Vector3 velocity, Vector3 spin)
    {
        float soot = 0f;
        Vector2 center = UnitCenter(clump[0]);
        for (int i = 0; i < scorches.Count; i++)
        {
            soot = Mathf.Max(soot, 1f - (center - scorches[i].point).magnitude / scorches[i].radius);
        }
        fx.QueueClump(material, surfaces, clump, transform, WallCorner, velocity, spin, soot);
        return WallPoint(center);
    }

    private static Vector2 UnitCenter(in BrickUnit unit)
    {
        return new Vector2((unit.column + unit.width * 0.5f) * BrickWallGrid.CellWidth, (unit.row + unit.height * 0.5f) * BrickWallGrid.CourseHeight);
    }

    private Vector3 WallPoint(Vector2 point) => transform.TransformPoint(point + WallCorner);

    private void RebuildMesh()
    {
        float offset = material != null ? material.looseOffset : 0f;
        float angle = material != null ? material.looseAngle : 0f;
        wallMesh.Rebuild(mesh, scorches, offset, angle);

        if (shape == null) return;
        meshFilter.sharedMesh = mesh;
        shape.Release();
        shape = null;
    }

    private void RebuildColliders()
    {
        grid.BuildRects(rects);
        FitColliders(rects);
        Destruction.RaiseStructureChanged();
    }

    private void FitColliders(List<BrickRect> cover)
    {
        for (int i = colliders.Count; i < cover.Count; i++)
        {
            BoxCollider added = gameObject.AddComponent<BoxCollider>();
            added.sharedMaterial = colliderMaterial;
            colliders.Add(added);
        }

        Vector2 corner = WallCorner;
        for (int i = 0; i < colliders.Count; i++)
        {
            BoxCollider box = colliders[i];
            if (i >= cover.Count)
            {
                box.enabled = false;
                continue;
            }

            BrickRect r = cover[i];
            box.center = new Vector3(corner.x + (r.column + r.width * 0.5f) * BrickWallGrid.CellWidth, corner.y + (r.row + r.height * 0.5f) * BrickWallGrid.CourseHeight, 0f);
            box.size = new Vector3(r.width * BrickWallGrid.CellWidth, r.height * BrickWallGrid.CourseHeight, BrickWallGrid.Depth);
            box.enabled = true;
        }
    }
}
