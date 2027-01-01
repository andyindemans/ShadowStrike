using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

// Vertex colour: r soot, g cracks, b tint of the brick, a surface (0 = face, 0.5 = broken joint, 1 = broken through)
[StructLayout(LayoutKind.Sequential)]
public struct BrickVertex
{
    public Vector3 position;
    public uint normal;
    public uint tangent;
    public Color32 color;
    public Vector2 uv;
}

// Quads, four vertices each, ordered so that one index pattern fits all
public sealed class BrickQuads
{
    public BrickVertex[] vertices;
    public int count;

    public BrickQuads(int capacity) => vertices = new BrickVertex[capacity];
}

// Burn mark of one explosion on a wall, in metres from the wall's bottom-left
public struct BrickScorch
{
    public Vector2 point;
    public float radius;
    public float side;          // sign of local z the explosion was on
}

// The cells a mesh is built from, with a border of one cell: indices into units, or what is there instead of a brick
public sealed class BrickView
{
    public const int Cut = -1;          // built end: opening or corner
    public const int Gap = -2;          // corner cell filled by the other wall
    public const int Broken = -3;
    public const int Edge = -4;         // end or top of the wall
    public const int Hidden = -5;       // the ground

    public BrickUnit[] units;
    public Vector2 origin;              // local position of the bottom-left
    public int Columns { get; private set; }
    public int Rows { get; private set; }
    private int[] codes = new int[64];

    public void Resize(int columns, int rows, int fill)
    {
        Columns = columns;
        Rows = rows;
        int count = (columns + 2) * (rows + 2);
        if (codes.Length < count) codes = new int[count];
        for (int i = 0; i < count; i++) codes[i] = fill;
    }

    public int this[int column, int row]
    {
        get => codes[(row + 1) * (Columns + 2) + column + 1];
        set => codes[(row + 1) * (Columns + 2) + column + 1] = value;
    }
}

// Turns bricks into quads for the ShadowStrike/Brick shader. A brick is a few flat quads until something next to it
// breaks away: then its edges are subdivided and chipped. Loose bricks are drawn askew, with all their sides.
public sealed class BrickMeshBuilder
{
    private const int StepsX = 2;                   // per cell of a chipped brick
    private const int StepsY = 2;
    private const int StepsZ = 2;
    private const float JointChip = 0.005f;         // m
    private const float SnapChip = 0.013f;
    private const float SillLip = 0.03f;
    private const float AtlasWidth = 0.8f;          // m covered by the brick textures
    private const float AtlasHeight = 1.08f;
    private const int SlotsPerRow = 4;
    private const int BatRow = 12;
    private const float CoreTile = 0.4f;            // m
    private const float ConcreteTile = 0.6f;

    private const float CellW = BrickWallGrid.CellWidth;
    private const float CellH = BrickWallGrid.CourseHeight;
    private const float HalfDepth = BrickWallGrid.Depth * 0.5f;
    private const float HalfJoint = BrickWallGrid.Joint * 0.5f;
    public const float MaxDepth = (HalfDepth + SillLip) * 2f;

    private const byte Face = 0;
    private const byte Joint = 128;
    private const byte Core = 255;

    private static readonly VertexAttributeDescriptor[] Layout =
    {
        new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
        new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
        new VertexAttributeDescriptor(VertexAttribute.Tangent, VertexAttributeFormat.SNorm8, 4),
        new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
        new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2),
    };

    private const MeshUpdateFlags UploadFlags = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;

    private static readonly SubMeshDescriptor[] subMeshes = new SubMeshDescriptor[2];      // brick, concrete
    private static int[] quadIndices = System.Array.Empty<int>();

    //Current job #================#
    private BrickView view;
    private BrickQuads brick;
    private BrickQuads concrete;
    private List<BrickScorch> scorches;
    private float looseOffset;
    private float looseAngle;
    private bool posed;
    private Matrix4x4 pose;

    private readonly BrickView clumpView = new BrickView();
    private readonly BrickQuads clumpBrick = new BrickQuads(1024);
    private readonly BrickQuads clumpConcrete = new BrickQuads(256);
    private readonly Vector3[] lattice = new Vector3[(StepsX + 1) * (StepsY + 1) * (StepsZ + 1)];

    public void Begin(BrickView source, BrickQuads brickTarget, BrickQuads concreteTarget, List<BrickScorch> marks, float offset, float angle)
    {
        view = source;
        brick = brickTarget;
        concrete = concreteTarget;
        brick.count = 0;
        concrete.count = 0;
        scorches = marks;
        looseOffset = offset;
        looseAngle = angle;
        posed = false;
    }

    public void EmitCells(int column, int row, int width, int height)
    {
        for (int r = row; r < row + height; r++)
        {
            for (int c = column; c < column + width; c++)
            {
                int code = view[c, r];
                if (code >= 0) EmitCell(c, r, code);
            }
        }
    }

    // Bricks that broke off together, centred on their bounds. center is where that was, in metres from the wall's bottom-left.
    public void BuildClump(List<BrickUnit> clump, Mesh mesh, out Vector2 center, out Vector3 size)
    {
        int column = int.MaxValue, row = int.MaxValue, right = 0, top = 0;
        for (int i = 0; i < clump.Count; i++)
        {
            BrickUnit unit = clump[i];
            column = Mathf.Min(column, unit.column);
            row = Mathf.Min(row, unit.row);
            right = Mathf.Max(right, unit.column + unit.width);
            top = Mathf.Max(top, unit.row + unit.height);
        }

        clumpView.Resize(right - column, top - row, BrickView.Broken);
        if (clumpView.units == null || clumpView.units.Length < clump.Count) clumpView.units = new BrickUnit[Mathf.Max(8, clump.Count)];
        for (int i = 0; i < clump.Count; i++)
        {
            BrickUnit unit = clump[i];
            unit.column -= column;
            unit.row -= row;
            unit.state = BrickState.Standing;
            clumpView.units[i] = unit;
            for (int r = 0; r < unit.height; r++)
            {
                for (int c = 0; c < unit.width; c++) clumpView[unit.column + c, unit.row + r] = i;
            }
        }

        size = new Vector3(clumpView.Columns * CellW, clumpView.Rows * CellH, HalfDepth * 2f);
        center = new Vector2((column + clumpView.Columns * 0.5f) * CellW, (row + clumpView.Rows * 0.5f) * CellH);
        clumpView.origin = new Vector2(-size.x * 0.5f, -size.y * 0.5f);

        Begin(clumpView, clumpBrick, clumpConcrete, null, 0f, 0f);
        EmitCells(0, 0, clumpView.Columns, clumpView.Rows);
        UploadClump(mesh, new Bounds(Vector3.zero, size + Vector3.one * MaxDepth * 0.5f));
    }

    // An irregular lump about 1 m across, to be scaled down
    public void BuildFragment(int seed, Mesh mesh)
    {
        const int steps = 2;
        Begin(clumpView, clumpBrick, clumpConcrete, null, 0f, 0f);
        for (int face = 0; face < 6; face++)
        {
            int axis = face / 2;
            float sign = (face & 1) == 0 ? -1f : 1f;
            Vector2 uv = new Vector2(Hash01(seed, face, 7), Hash01(seed, face, 9));
            Vector2 stepU = new Vector2(0.06f, 0f), stepV = new Vector2(0f, 0.06f);
            var color = new Color32(0, 0, (byte)(Hash01(seed, 1, 2) * 255f), Hash01(seed, face, 3) < 0.25f ? Joint : Core);
            for (int j = 0; j < steps; j++)
            {
                for (int i = 0; i < steps; i++)
                {
                    Vector3 a = FragmentPoint(axis, sign, i, j, steps, seed);
                    Vector3 b = FragmentPoint(axis, sign, i + 1, j, steps, seed);
                    Vector3 c = FragmentPoint(axis, sign, i, j + 1, steps, seed);
                    Vector3 d = FragmentPoint(axis, sign, i + 1, j + 1, steps, seed);
                    Quad(brick, a, b, c, d, uv, uv + stepU, uv + stepV, uv + stepU + stepV, a + b + c + d, color, color, color, color);
                }
            }
        }
        UploadClump(mesh, new Bounds(Vector3.zero, Vector3.one * 1.3f));
    }

    private static Vector3 FragmentPoint(int axis, float sign, int i, int j, int steps, int seed)
    {
        Vector3 p = Vector3.zero;
        p[axis] = sign;
        p[(axis + 1) % 3] = i * 2f / steps - 1f;
        p[(axis + 2) % 3] = j * 2f / steps - 1f;
        int key = Mathf.RoundToInt(p.x) + 1 + (Mathf.RoundToInt(p.y) + 1) * 3 + (Mathf.RoundToInt(p.z) + 1) * 9;
        return Vector3.Lerp(p, p.normalized, 0.6f) * (0.5f * Mathf.Lerp(0.6f, 1.1f, Hash01(seed, key, 5)));
    }

    // Starts an upload of brickCount + concreteCount vertices; the vertices follow through UploadQuads, brick first
    public static void BeginUpload(Mesh mesh, int brickCount, int concreteCount, Bounds bounds)
    {
        int vertexCount = brickCount + concreteCount;
        int indexCount = vertexCount / 4 * 6;
        EnsureQuadIndices(indexCount);

        mesh.Clear();
        mesh.SetVertexBufferParams(vertexCount, Layout);
        mesh.SetIndexBufferParams(indexCount, IndexFormat.UInt32);
        mesh.SetIndexBufferData(quadIndices, 0, 0, indexCount, UploadFlags);
        int brickIndices = brickCount / 4 * 6;
        subMeshes[0] = new SubMeshDescriptor(0, brickIndices) { bounds = bounds, vertexCount = brickCount };
        subMeshes[1] = new SubMeshDescriptor(brickIndices, indexCount - brickIndices) { bounds = bounds, firstVertex = brickCount, vertexCount = concreteCount };
        mesh.SetSubMeshes(subMeshes, 0, subMeshes.Length, UploadFlags);
        mesh.bounds = bounds;
    }

    public static int UploadQuads(Mesh mesh, BrickQuads quads, int start)
    {
        if (quads.count > 0) mesh.SetVertexBufferData(quads.vertices, 0, start, quads.count, 0, UploadFlags);
        return start + quads.count;
    }

    private void UploadClump(Mesh mesh, Bounds bounds)
    {
        BeginUpload(mesh, brick.count, concrete.count, bounds);
        UploadQuads(mesh, concrete, UploadQuads(mesh, brick, 0));
    }

    private static void EnsureQuadIndices(int count)
    {
        if (quadIndices.Length >= count) return;

        quadIndices = new int[Mathf.CeilToInt(Mathf.NextPowerOfTwo(count) / 6f) * 6];
        for (int i = 0, v = 0; i < quadIndices.Length; i += 6, v += 4)
        {
            quadIndices[i] = v;
            quadIndices[i + 1] = v + 1;
            quadIndices[i + 2] = v + 2;
            quadIndices[i + 3] = v + 3;
            quadIndices[i + 4] = v + 2;
            quadIndices[i + 5] = v + 1;
        }
    }

    private void EmitCell(int column, int row, int code)
    {
        ref BrickUnit unit = ref view.units[code];
        bool loose = unit.state == BrickState.Loose;
        if (loose) SetPose(unit);

        if (unit.kind == BrickKind.Sill)
        {
            if (column == unit.column && row == unit.row) EmitSill(unit);
        }
        else if (TouchesBroken(column, row)) EmitChipped(column, row, code, unit);
        else EmitPlain(column, row, code, unit);

        posed = false;
    }

    private void SetPose(in BrickUnit unit)
    {
        float strength = Mathf.Abs(unit.push);
        Vector3 center = new Vector3(view.origin.x + (unit.column + unit.width * 0.5f) * CellW, view.origin.y + (unit.row + unit.height * 0.5f) * CellH, 0f);
        Vector3 turn = new Vector3(Hash11(unit.seed, 1, 0) * 0.6f, Hash11(unit.seed, 2, 0), Hash11(unit.seed, 3, 0) * 0.35f) * (looseAngle * strength);
        Vector3 shift = new Vector3(Hash11(unit.seed, 4, 0) * 0.002f, -0.001f, unit.push * looseOffset * Mathf.Lerp(0.2f, 1f, Hash01(unit.seed, 5, 0)));
        pose = Matrix4x4.TRS(center + shift, Quaternion.Euler(turn), Vector3.one) * Matrix4x4.Translate(-center);
        posed = true;
    }

    private bool TouchesBroken(int column, int row)
    {
        for (int r = row - 1; r <= row + 1; r++)
        {
            for (int c = column - 1; c <= column + 1; c++)
            {
                if (view[c, r] == BrickView.Broken) return true;
            }
        }
        return false;
    }

    // A side shows when nothing stands against it, or when one of the two bricks there is loose
    private bool IsExposed(int neighbour, int code)
    {
        if (neighbour < 0) return neighbour != BrickView.Hidden;
        return neighbour != code && (view.units[neighbour].state == BrickState.Loose || view.units[code].state == BrickState.Loose);
    }

    private static byte SideSurface(int neighbour, bool snapped)
    {
        if (neighbour == BrickView.Broken) return snapped ? Core : Joint;
        return neighbour >= 0 ? Joint : Face;
    }

    private static byte BedSurface(int neighbour, bool isConcrete)
    {
        return isConcrete && neighbour < 0 && neighbour != BrickView.Broken ? Face : Joint;
    }

    //Built ends stop at the brick, without the half joint; next to a corner cell the joint is widened to meet the other wall
    private static float Trim(int neighbour)
    {
        if (neighbour == BrickView.Cut) return HalfJoint;
        return neighbour == BrickView.Gap ? -HalfJoint : 0f;
    }

    private void EmitPlain(int column, int row, int code, in BrickUnit unit)
    {
        int left = view[column - 1, row];
        int right = view[column + 1, row];
        int above = view[column, row + 1];
        int below = view[column, row - 1];

        float x0 = view.origin.x + column * CellW + Trim(left);
        float x1 = view.origin.x + (column + 1) * CellW - Trim(right);
        float y0 = view.origin.y + row * CellH;
        float y1 = y0 + CellH;
        const float z0 = -HalfDepth, z1 = HalfDepth;

        if (posed)
        {
            FlatQuad(unit, column, row, new Vector3(x0, y0, z0), new Vector3(x1, y0, z0), new Vector3(x0, y1, z0), new Vector3(x1, y1, z0), Vector3.back, Face);
            FlatQuad(unit, column, row, new Vector3(x0, y0, z1), new Vector3(x1, y0, z1), new Vector3(x0, y1, z1), new Vector3(x1, y1, z1), Vector3.forward, Face);
        }
        else
        {
            EmitFaces(unit, column, row, x0, x1, y0, y1);
        }

        if (IsExposed(left, code)) FlatQuad(unit, column, row, new Vector3(x0, y0, z0), new Vector3(x0, y0, z1), new Vector3(x0, y1, z0), new Vector3(x0, y1, z1), Vector3.left, SideSurface(left, false));
        if (IsExposed(right, code)) FlatQuad(unit, column, row, new Vector3(x1, y0, z0), new Vector3(x1, y0, z1), new Vector3(x1, y1, z0), new Vector3(x1, y1, z1), Vector3.right, SideSurface(right, false));
        if (IsExposed(above, code)) FlatQuad(unit, column, row, new Vector3(x0, y1, z0), new Vector3(x1, y1, z0), new Vector3(x0, y1, z1), new Vector3(x1, y1, z1), Vector3.up, BedSurface(above, unit.IsConcrete));
        if (IsExposed(below, code)) FlatQuad(unit, column, row, new Vector3(x0, y0, z0), new Vector3(x1, y0, z0), new Vector3(x0, y0, z1), new Vector3(x1, y0, z1), Vector3.down, BedSurface(below, unit.IsConcrete));
    }

    private static readonly uint BackNormal = Pack(Vector3.back, 0f);
    private static readonly uint BackTangent = Pack(Vector3.right, -1f);
    private static readonly uint FrontNormal = Pack(Vector3.forward, 0f);
    private static readonly uint FrontTangent = Pack(Vector3.right, 1f);

    // Both faces of an undamaged cell, most of every wall, written directly
    private void EmitFaces(in BrickUnit unit, int column, int row, float x0, float x1, float y0, float y1)
    {
        BrickQuads target = unit.IsConcrete ? concrete : brick;
        Reserve(target, 8);
        BrickVertex[] v = target.vertices;
        int n = target.count;
        target.count += 8;

        Vector2 uv0 = Uv(unit, column, row, new Vector3(x0, y0, 0f), Vector3.back, Face);
        Vector2 uv1 = Uv(unit, column, row, new Vector3(x1, y1, 0f), Vector3.back, Face);
        byte crack = (byte)(Mathf.Clamp01(unit.damage) * 255f);
        byte tint = (byte)((unit.seed >> 4) & 255);

        for (int i = 0; i < 4; i++)
        {
            bool right = (i & 1) != 0;
            bool top = (i & 2) != 0;
            var position = new Vector3(right ? x1 : x0, top ? y1 : y0, -HalfDepth);
            var uv = new Vector2(right ? uv1.x : uv0.x, top ? uv1.y : uv0.y);
            Soot(position, out byte sootBack, out byte sootFront);

            ref BrickVertex back = ref v[n + (i == 1 ? 2 : i == 2 ? 1 : i)];
            back.position = position;
            back.normal = BackNormal;
            back.tangent = BackTangent;
            back.color = new Color32(sootBack, crack, tint, Face);
            back.uv = uv;

            position.z = HalfDepth;
            ref BrickVertex front = ref v[n + 4 + i];
            front.position = position;
            front.normal = FrontNormal;
            front.tangent = FrontTangent;
            front.color = new Color32(sootFront, crack, tint, Face);
            front.uv = uv;
        }
    }

    private void EmitChipped(int column, int row, int code, in BrickUnit unit)
    {
        int left = view[column - 1, row];
        int right = view[column + 1, row];
        int above = view[column, row + 1];
        int below = view[column, row - 1];

        for (int k = 0; k <= StepsZ; k++)
        {
            for (int j = 0; j <= StepsY; j++)
            {
                for (int i = 0; i <= StepsX; i++) lattice[Lattice(i, j, k)] = LatticePoint(column, row, i, j, k, left, right);
            }
        }

        for (int j = 0; j < StepsY; j++)
        {
            for (int i = 0; i < StepsX; i++)
            {
                PatchQuad(unit, column, row, Lattice(i, j, 0), Lattice(i + 1, j, 0), Lattice(i, j + 1, 0), Lattice(i + 1, j + 1, 0), Vector3.back, Face);
                PatchQuad(unit, column, row, Lattice(i, j, StepsZ), Lattice(i + 1, j, StepsZ), Lattice(i, j + 1, StepsZ), Lattice(i + 1, j + 1, StepsZ), Vector3.forward, Face);
            }
        }

        if (IsExposed(left, code)) SideX(unit, column, row, 0, Vector3.left, SideSurface(left, unit.snappedSide < 0));
        if (IsExposed(right, code)) SideX(unit, column, row, StepsX, Vector3.right, SideSurface(right, unit.snappedSide > 0));
        if (IsExposed(above, code)) SideY(unit, column, row, StepsY, Vector3.up, BedSurface(above, unit.IsConcrete));
        if (IsExposed(below, code)) SideY(unit, column, row, 0, Vector3.down, BedSurface(below, unit.IsConcrete));
    }

    private void SideX(in BrickUnit unit, int column, int row, int i, Vector3 normal, byte surface)
    {
        for (int k = 0; k < StepsZ; k++)
        {
            for (int j = 0; j < StepsY; j++) PatchQuad(unit, column, row, Lattice(i, j, k), Lattice(i, j, k + 1), Lattice(i, j + 1, k), Lattice(i, j + 1, k + 1), normal, surface);
        }
    }

    private void SideY(in BrickUnit unit, int column, int row, int j, Vector3 normal, byte surface)
    {
        for (int k = 0; k < StepsZ; k++)
        {
            for (int i = 0; i < StepsX; i++) PatchQuad(unit, column, row, Lattice(i, j, k), Lattice(i + 1, j, k), Lattice(i, j, k + 1), Lattice(i + 1, j, k + 1), normal, surface);
        }
    }

    private static int Lattice(int i, int j, int k) => (k * (StepsY + 1) + j) * (StepsX + 1) + i;

    // Neighbouring cells share the offset of a point between them, so the chipped surface stays closed
    private Vector3 LatticePoint(int column, int row, int i, int j, int k, int left, int right)
    {
        Vector3 p = new Vector3(
            view.origin.x + (column + (float)i / StepsX) * CellW,
            view.origin.y + (row + (float)j / StepsY) * CellH,
            -HalfDepth + k * (HalfDepth * 2f / StepsZ));
        if (i == 0) p.x += Trim(left);
        if (i == StepsX) p.x -= Trim(right);
        if (i != 0 && i != StepsX && j != 0 && j != StepsY) return p;

        int c0 = i == 0 ? column - 1 : column;
        int c1 = i == StepsX ? column + 1 : column;
        int r0 = j == 0 ? row - 1 : row;
        int r1 = j == StepsY ? row + 1 : row;
        int x = column * StepsX + i;
        int y = row * StepsY + j;

        bool broken = false;
        float chip = JointChip;
        int seed = 0;
        for (int r = r0; r <= r1; r++)
        {
            for (int c = c0; c <= c1; c++)
            {
                int code = view[c, r];
                if (code == BrickView.Broken) broken = true;
                if (code < 0) continue;

                ref BrickUnit unit = ref view.units[code];
                seed = Mathf.Max(seed, unit.seed);
                if ((unit.snappedSide < 0 && x == unit.column * StepsX) || (unit.snappedSide > 0 && x == (unit.column + unit.width) * StepsX)) chip = SnapChip;
            }
        }
        if (!broken) return p;

        int key = y * 64 + k;
        p.x += Hash11(seed, x * 3 + 1, key) * chip;
        p.y += Hash11(seed, x * 3 + 2, key) * JointChip;
        float inward = Hash01(seed, x * 3 + 3, key);
        if (k == 0) p.z += inward * inward * chip * 1.5f;
        if (k == StepsZ) p.z -= inward * inward * chip * 1.5f;
        return p;
    }

    private void EmitSill(in BrickUnit unit)
    {
        float x0 = view.origin.x + unit.column * CellW;
        float x1 = x0 + unit.width * CellW;
        float y0 = view.origin.y + unit.row * CellH;
        float y1 = y0 + unit.height * CellH;
        const float z0 = -HalfDepth - SillLip, z1 = HalfDepth;
        int column = unit.column, row = unit.row;
        FlatQuad(unit, column, row, new Vector3(x0, y0, z0), new Vector3(x1, y0, z0), new Vector3(x0, y1, z0), new Vector3(x1, y1, z0), Vector3.back, Face);
        FlatQuad(unit, column, row, new Vector3(x0, y0, z1), new Vector3(x1, y0, z1), new Vector3(x0, y1, z1), new Vector3(x1, y1, z1), Vector3.forward, Face);
        FlatQuad(unit, column, row, new Vector3(x0, y0, z0), new Vector3(x0, y0, z1), new Vector3(x0, y1, z0), new Vector3(x0, y1, z1), Vector3.left, Face);
        FlatQuad(unit, column, row, new Vector3(x1, y0, z0), new Vector3(x1, y0, z1), new Vector3(x1, y1, z0), new Vector3(x1, y1, z1), Vector3.right, Face);
        FlatQuad(unit, column, row, new Vector3(x0, y1, z0), new Vector3(x1, y1, z0), new Vector3(x0, y1, z1), new Vector3(x1, y1, z1), Vector3.up, Face);
        FlatQuad(unit, column, row, new Vector3(x0, y0, z0), new Vector3(x1, y0, z0), new Vector3(x0, y0, z1), new Vector3(x1, y0, z1), Vector3.down, Face);
    }

    private void PatchQuad(in BrickUnit unit, int column, int row, int a, int b, int c, int d, Vector3 facing, byte surface)
    {
        FlatQuad(unit, column, row, lattice[a], lattice[b], lattice[c], lattice[d], facing, surface);
    }

    private void FlatQuad(in BrickUnit unit, int column, int row, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 facing, byte surface)
    {
        Quad(unit.IsConcrete ? concrete : brick, a, b, c, d,
            Uv(unit, column, row, a, facing, surface), Uv(unit, column, row, b, facing, surface),
            Uv(unit, column, row, c, facing, surface), Uv(unit, column, row, d, facing, surface),
            facing,
            Tone(unit, a, facing, surface), Tone(unit, b, facing, surface), Tone(unit, c, facing, surface), Tone(unit, d, facing, surface));
    }

    private Vector2 Uv(in BrickUnit unit, int column, int row, Vector3 p, Vector3 facing, byte surface)
    {
        float x = p.x - view.origin.x;
        float y = p.y - view.origin.y;
        bool sideways = facing.x != 0f;
        bool flat = facing.y != 0f;

        if (unit.IsConcrete || surface != Face || flat)
        {
            float tile = unit.IsConcrete && surface == Face ? ConcreteTile : CoreTile;
            float shift = (unit.seed & 1023) * 0.013f;
            if (sideways) return new Vector2((p.z + shift) / tile, (y + shift) / tile);
            return new Vector2((x + shift) / tile, ((flat ? p.z : y) + shift) / tile);
        }

        const int batsPerRow = SlotsPerRow * 2;
        float v = y - row * CellH;
        if (sideways)
        {
            int slot = (unit.seed >> 8) & (BrickWallGrid.BatSlots - 1);
            return new Vector2(((slot % batsPerRow) * CellW + p.z + HalfDepth + HalfJoint) / AtlasWidth, ((BatRow + slot / batsPerRow) * CellH + v) / AtlasHeight);
        }

        float u = x - (unit.column - unit.slotCell) * CellW;
        bool stretcher = unit.kind == BrickKind.Stretcher || unit.snappedSide != 0;
        return stretcher
            ? new Vector2(((unit.slot % SlotsPerRow) * CellW * 2f + u) / AtlasWidth, ((unit.slot / SlotsPerRow) * CellH + v) / AtlasHeight)
            : new Vector2(((unit.slot % batsPerRow) * CellW + u) / AtlasWidth, ((BatRow + unit.slot / batsPerRow) * CellH + v) / AtlasHeight);
    }

    private Color32 Tone(in BrickUnit unit, Vector3 p, Vector3 facing, byte surface)
    {
        Soot(p, out byte back, out byte front);
        byte soot = facing.z < 0f ? back : facing.z > 0f ? front : (byte)Mathf.Max(back, front);
        return new Color32(soot, (byte)(Mathf.Clamp01(unit.damage) * 255f), (byte)((unit.seed >> 4) & 255), surface);
    }

    // Soot on the -z and the +z face at a point; the face turned away from the explosion gets little
    private void Soot(Vector3 p, out byte back, out byte front)
    {
        back = 0;
        front = 0;
        if (scorches == null) return;

        float x = p.x - view.origin.x;
        float y = p.y - view.origin.y;
        for (int i = 0; i < scorches.Count; i++)
        {
            BrickScorch scorch = scorches[i];
            float dx = x - scorch.point.x;
            float dy = y - scorch.point.y;
            float near = 1f - Mathf.Sqrt(dx * dx + dy * dy) / scorch.radius;
            if (near <= 0f) continue;

            byte facing = (byte)(near * 255f);
            byte away = (byte)(near * 64f);
            back = (byte)Mathf.Max(back, scorch.side < 0f ? facing : away);
            front = (byte)Mathf.Max(front, scorch.side < 0f ? away : facing);
        }
    }

    private static void Reserve(BrickQuads target, int vertices)
    {
        if (target.count + vertices > target.vertices.Length) System.Array.Resize(ref target.vertices, Mathf.Max(64, target.vertices.Length * 2));
    }

    private void Quad(BrickQuads target, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 uvA, Vector2 uvB, Vector2 uvC, Vector2 uvD, Vector3 facing,
        Color32 colorA, Color32 colorB, Color32 colorC, Color32 colorD)
    {
        if (posed)
        {
            a = pose.MultiplyPoint3x4(a);
            b = pose.MultiplyPoint3x4(b);
            c = pose.MultiplyPoint3x4(c);
            d = pose.MultiplyPoint3x4(d);
            facing = pose.MultiplyVector(facing);
        }

        Vector3 normal = Vector3.Cross(d - a, c - b);
        bool flipped = Vector3.Dot(normal, facing) < 0f;
        if (flipped) normal = -normal;
        normal.Normalize();

        Vector3 along = b + d - a - c;
        Vector3 tangent = (along - normal * Vector3.Dot(along, normal)).normalized;
        float handedness = Vector3.Dot(Vector3.Cross(normal, tangent), c + d - a - b) < 0f ? -1f : 1f;
        uint packedNormal = Pack(normal, 0f);
        uint packedTangent = Pack(tangent, handedness);

        Reserve(target, 4);
        BrickVertex[] v = target.vertices;
        int n = target.count;
        target.count += 4;
        v[n] = new BrickVertex { position = a, normal = packedNormal, tangent = packedTangent, color = colorA, uv = uvA };
        v[flipped ? n + 2 : n + 1] = new BrickVertex { position = b, normal = packedNormal, tangent = packedTangent, color = colorB, uv = uvB };
        v[flipped ? n + 1 : n + 2] = new BrickVertex { position = c, normal = packedNormal, tangent = packedTangent, color = colorC, uv = uvC };
        v[n + 3] = new BrickVertex { position = d, normal = packedNormal, tangent = packedTangent, color = colorD, uv = uvD };
    }

    private static uint Pack(Vector3 v, float w)
    {
        return (uint)(byte)(sbyte)Mathf.RoundToInt(v.x * 127f)
            | (uint)(byte)(sbyte)Mathf.RoundToInt(v.y * 127f) << 8
            | (uint)(byte)(sbyte)Mathf.RoundToInt(v.z * 127f) << 16
            | (uint)(byte)(sbyte)Mathf.RoundToInt(w * 127f) << 24;
    }

    private static float Hash11(int seed, int a, int b) => Hash01(seed, a, b) * 2f - 1f;

    private static float Hash01(int seed, int a, int b)
    {
        unchecked
        {
            uint h = (uint)seed * 374761393u + (uint)a * 668265263u + (uint)b * 2246822519u;
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777216f;
        }
    }
}
