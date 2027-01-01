using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[System.Flags]
public enum DrywallFaces
{
    None = 0,
    Front = 1,      // -z
    Back = 2,       // +z
    Both = Front | Back,
}

// A drywall sheet on a unit Cube scaled to (width, height, thickness). Hits punch holes and craters into a damage
// mask drawn by the ShadowStrike/Drywall shader; broken cells are cut out of the collision, and pieces that lose
// their hold on the frame fall away. Rounds pass through (IPenetrable); explosions breach it (IBlastable).
[RequireComponent(typeof(MeshRenderer), typeof(BoxCollider))]
public class DrywallPanel : MonoBehaviour, IDamageable, IPenetrable, IBlastable
{
    private const float BlastJitter = 0.35f;
    private const float BlastChunkSpeed = 2.5f;

    public static readonly int DamageMaskId = Shader.PropertyToID("_DamageMask");
    public static readonly int DamageMaskTexelSizeId = Shader.PropertyToID("_DamageMask_TexelSize");
    public static readonly int PaintedFacesId = Shader.PropertyToID("_PaintedFaces");

    //Config #=====================#
    public DrywallMaterial material;
    public DrywallEdges anchoredEdges = DrywallEdges.All;
    public float studSpacing;                        // m from the left edge; 0 = held at the anchored edges only
    public DrywallFaces paintedFaces = DrywallFaces.Both;

    //Events #=====================#
    public event System.Action OnDamaged;            // the first hit only

    //Runtime #====================#
    private MeshRenderer meshRenderer;
    private Material surface;
    private MaterialPropertyBlock block;
    private DrywallCellGrid grid;
    private DrywallDamageMask mask;
    private DrywallFX fx;
    private readonly List<BoxCollider> colliders = new List<BoxCollider>();
    private readonly List<int> brokenCells = new List<int>();
    private readonly List<DrywallCellRect> rects = new List<DrywallCellRect>();
    private Vector3 size;
    private Vector3 lastShotDirection;
    private Vector3 lastExitNormal;
    private bool structureDirty;

    public float PenetrationDamageMultiplier => material != null ? material.penetrationDamageMultiplier : 1f;

    public static Vector4 FacesVector(DrywallFaces faces)
    {
        return new Vector4((faces & DrywallFaces.Front) != 0 ? 1f : 0f, (faces & DrywallFaces.Back) != 0 ? 1f : 0f, 0f, 0f);
    }

    private void Awake()
    {
        meshRenderer = GetComponent<MeshRenderer>();
        surface = meshRenderer.sharedMaterial;
        GetComponents(colliders);
        Vector3 scale = transform.lossyScale;
        size = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
        block = new MaterialPropertyBlock();
        PushProperties();

        //Build the debris pool at load, not in the frame of the first hit
        if (material != null) fx = DrywallFX.For(material);
    }

    private void OnDestroy()
    {
        mask?.Dispose();
    }

    public void TakeDamage(float amount, Vector3 hitPoint, Vector3 hitNormal, Transform source)
    {
        if (material == null || amount <= 0f) return;
        EnsureDamageState();
        if (grid.IntactCount == 0) return;
        enabled = true;

        Vector3 shotDirection = ShotDirection(hitPoint, hitNormal, source);
        bool enteredFront = EntersFront(hitNormal, shotDirection);
        Vector3 entryNormal = enteredFront ? -transform.forward : transform.forward;
        lastShotDirection = shotDirection;
        lastExitNormal = -entryNormal;

        Vector3 local = transform.InverseTransformPoint(hitPoint);
        Vector2 point = new Vector2((local.x + 0.5f) * size.x, (local.y + 0.5f) * size.y);
        float scale = Mathf.Clamp(Mathf.Sqrt(amount / material.referenceDamage), material.minDamageScale, material.maxDamageScale);

        StampShot(point, scale, enteredFront);

        brokenCells.Clear();
        grid.ApplyDamage(point.x, point.y, material.damageRadius * scale, amount, material.cellHealth, brokenCells);
        if (brokenCells.Count > 0)
        {
            BreakCells(brokenCells, false, 1f, material.maxChunksPerHit);
            structureDirty = true;
        }

        fx.EmitImpact(material, hitPoint, entryNormal, hitPoint - entryNormal * size.z, shotDirection);
    }

    // The blast sphere cuts the sheet's mid-plane in a disc; damage falls off with distance to the plane and across the disc
    public void TakeBlast(Vector3 center, float radius, float damage, Transform source)
    {
        if (material == null || damage <= 0f || radius <= 0f) return;

        Vector3 local = transform.InverseTransformPoint(center);
        float planeDistance = Mathf.Abs(local.z) * size.z;
        if (planeDistance >= radius) return;

        float planeRadius = Mathf.Sqrt(radius * radius - planeDistance * planeDistance);
        float outsideX = Mathf.Max(Mathf.Abs(local.x) - 0.5f, 0f) * size.x;
        float outsideY = Mathf.Max(Mathf.Abs(local.y) - 0.5f, 0f) * size.y;
        if (outsideX * outsideX + outsideY * outsideY >= planeRadius * planeRadius) return;

        EnsureDamageState();
        if (grid.IntactCount == 0) return;
        enabled = true;

        Vector3 blastSideNormal = local.z < 0f ? -transform.forward : transform.forward;
        lastShotDirection = -blastSideNormal;
        lastExitNormal = -blastSideNormal;

        Vector2 point = new Vector2((local.x + 0.5f) * size.x, (local.y + 0.5f) * size.y);
        float planeDamage = damage * (1f - planeDistance / radius);

        brokenCells.Clear();
        grid.ApplyDamage(point.x, point.y, planeRadius, planeDamage, material.cellHealth, brokenCells, BlastJitter);
        if (brokenCells.Count == 0) return;

        BreakCells(brokenCells, false, BlastChunkSpeed, material.maxChunksPerBlast);
        structureDirty = true;

        Vector3 faceCenter = transform.TransformPoint(new Vector3(Mathf.Clamp(local.x, -0.5f, 0.5f), Mathf.Clamp(local.y, -0.5f, 0.5f), 0f));
        fx.EmitDust(material, faceCenter - blastSideNormal * 0.05f, -blastSideNormal, 1f, material.exitDustPerHit * 4, BlastChunkSpeed);
    }

    // Runs only after a hit; an untouched panel costs nothing per frame
    private void LateUpdate()
    {
        enabled = false;
        if (structureDirty)
        {
            structureDirty = false;
            brokenCells.Clear();
            grid.DetachUnsupported(brokenCells);
            if (brokenCells.Count > 0) BreakCells(brokenCells, true, 1f, material.maxIslandChunks);
            RebuildColliders();
        }
        mask?.ApplyIfDirty();
    }

    private void EnsureDamageState()
    {
        if (grid != null) return;

        grid = new DrywallCellGrid(size.x, size.y, material.cellSize, anchoredEdges, studSpacing);
        mask = new DrywallDamageMask(new Vector2(size.x, size.y), material.maskTexelsPerMeter, material.maxMaskSize);
        fx = DrywallFX.For(material);
        meshRenderer.sharedMaterial = DamagedSurface.Of(surface, RenderQueue.AlphaTest);
        PushProperties();
        OnDamaged?.Invoke();
    }

    private void PushProperties()
    {
        meshRenderer.GetPropertyBlock(block);
        block.SetVector(PaintedFacesId, FacesVector(paintedFaces));
        if (mask != null)
        {
            block.SetTexture(DamageMaskId, mask.Texture);
            block.SetVector(DamageMaskTexelSizeId, mask.TexelSize);
        }
        meshRenderer.SetPropertyBlock(block);
    }

    private static Vector3 ShotDirection(Vector3 hitPoint, Vector3 hitNormal, Transform source)
    {
        Vector3 fallback = -hitNormal;
        if (source == null) return fallback;

        Vector3 direction = hitPoint - source.position;
        if (direction.sqrMagnitude < 1e-4f) return fallback;
        direction.Normalize();
        return Vector3.Dot(direction, fallback) > 0.1f ? direction : fallback;
    }

    // The front face looks down -z. Hits on the thin edges count by which way the round travels.
    private bool EntersFront(Vector3 hitNormal, Vector3 shotDirection)
    {
        float facing = Vector3.Dot(hitNormal, transform.forward);
        if (Mathf.Abs(facing) > 0.5f) return facing < 0f;
        return Vector3.Dot(shotDirection, transform.forward) > 0f;
    }

    private void StampShot(Vector2 point, float scale, bool enteredFront)
    {
        DrywallMaskChannel entryFace = enteredFront ? DrywallMaskChannel.FrontSpall : DrywallMaskChannel.BackSpall;
        DrywallMaskChannel exitFace = enteredFront ? DrywallMaskChannel.BackSpall : DrywallMaskChannel.FrontSpall;
        float irregularity = material.spallIrregularity;

        float hole = material.bulletHoleRadius * scale;
        float entry = material.entrySpallRadius * scale;
        float exit = material.exitSpallRadius * scale;
        mask.StampDisc(DrywallMaskChannel.Hole, point, hole, hole, irregularity * 0.3f);
        mask.StampDisc(entryFace, point, entry, entry * 0.8f, irregularity * 0.5f);
        mask.StampDisc(exitFace, point, exit, exit, irregularity);
    }

    private void BreakCells(List<int> cells, bool detached, float speedScale, int budget)
    {
        float cell = Mathf.Max(grid.CellWidth, grid.CellHeight);
        float holeRadius = cell * material.brokenCellHoleRadius;
        float spallRadius = cell * material.brokenCellSpallRadius;

        float chance = Mathf.Min(1f, (float)budget / cells.Count);
        float grow = Mathf.Sqrt(1f / Mathf.Max(chance, 1e-3f));

        Vector2 halfCell = new Vector2(grid.CellWidth * 0.5f, grid.CellHeight * 0.5f);

        for (int k = 0; k < cells.Count; k++)
        {
            int index = cells[k];
            Vector2 center = new Vector2(grid.CenterX(index), grid.CenterY(index));

            //Only the rim of a hole shows its outline and crumbled edge; cells inside it are clipped anyway
            if (grid.HasIntactNeighbour(index))
            {
                mask.StampDisc(DrywallMaskChannel.Removed, center, holeRadius, cell * 0.4f, material.spallIrregularity * 0.4f);
                mask.StampDisc(DrywallMaskChannel.FrontSpall, center, spallRadius, cell * 0.6f, material.spallIrregularity);
                mask.StampDisc(DrywallMaskChannel.BackSpall, center, spallRadius, cell * 0.6f, material.spallIrregularity);
            }
            else
            {
                mask.FillCell(DrywallMaskChannel.Removed, center - halfCell, center + halfCell);
            }

            if (Random.value > chance) continue;
            Vector3 position = CellWorldPosition(index);
            SpawnChunk(position, grow, detached, speedScale);
            fx.EmitDust(material, position + lastExitNormal * 0.03f, detached ? Vector3.down : lastShotDirection, 0.8f, material.dustPerBrokenCell, detached ? 0.3f : speedScale);
        }
    }

    private void SpawnChunk(Vector3 cellPosition, float grow, bool detached, float speedScale)
    {
        float s = Random.Range(material.chunkSizeRange.x, material.chunkSizeRange.y) * grow;
        Vector3 chunkScale = new Vector3(
            Mathf.Min(grid.CellWidth * s, material.maxChunkSize),
            Mathf.Min(grid.CellHeight * s, material.maxChunkSize),
            size.z);

        Vector3 position = cellPosition + lastExitNormal * (size.z + 0.005f);
        Quaternion rotation = transform.rotation * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
        Vector3 velocity = detached
            ? lastShotDirection * (material.chunkSpeed * 0.15f) + Random.insideUnitSphere * (material.chunkScatter * 0.25f)
            : (lastShotDirection * (material.chunkSpeed * Random.Range(0.5f, 1.2f)) + Random.insideUnitSphere * material.chunkScatter) * speedScale;

        fx.SpawnChunk(material, surface, FacesVector(paintedFaces), position, rotation, chunkScale, velocity);
    }

    private Vector3 CellWorldPosition(int index)
    {
        return transform.TransformPoint(new Vector3(grid.CenterX(index) / size.x - 0.5f, grid.CenterY(index) / size.y - 0.5f, 0f));
    }

    private void RebuildColliders()
    {
        grid.BuildRects(rects);

        for (int i = colliders.Count; i < rects.Count; i++)
        {
            BoxCollider added = gameObject.AddComponent<BoxCollider>();
            if (colliders.Count > 0) added.sharedMaterial = colliders[0].sharedMaterial;
            colliders.Add(added);
        }

        for (int i = 0; i < colliders.Count; i++)
        {
            BoxCollider box = colliders[i];
            if (i >= rects.Count)
            {
                box.enabled = false;
                continue;
            }

            DrywallCellRect r = rects[i];
            box.center = new Vector3((r.column + r.width * 0.5f) / grid.Columns - 0.5f, (r.row + r.height * 0.5f) / grid.Rows - 0.5f, 0f);
            box.size = new Vector3((float)r.width / grid.Columns, (float)r.height / grid.Rows, 1f);
            box.enabled = true;
        }

        if (grid.IntactCount == 0) meshRenderer.enabled = false;
        Destruction.RaiseStructureChanged();
    }
}
