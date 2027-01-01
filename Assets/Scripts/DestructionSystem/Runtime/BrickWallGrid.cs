using System;
using System.Collections.Generic;

public enum BrickKind : byte
{
    Stretcher,      // 2 cells
    Bat,            // half brick, 1 cell
    Lintel,         // concrete beam over an opening
    Sill,           // concrete slab under a window
}

public enum BrickState : byte
{
    Standing,
    Loose,          // knocked askew, still carrying
    Gone,
}

public enum BrickEnd
{
    Flush,          // straight end, for standing free or against another flush end
    Interlocked,    // every other course leaves its last half brick to the wall meeting this one at a corner
}

// Metres; center counts from the middle of the wall, bottom from its foot. Snapped to whole cells and courses.
[Serializable]
public struct BrickOpening
{
    public float center;
    public float bottom;
    public float width;
    public float height;
}

public struct BrickRect
{
    public int column;
    public int row;
    public int width;
    public int height;
}

public struct BrickUnit
{
    public int column;
    public int row;
    public int width;           // cells
    public int height;          // courses
    public BrickKind kind;
    public BrickState state;
    public float damage;        // share of its health; 1 = broken out
    public int slot;            // brick face picture
    public int slotCell;        // half of a stretcher picture its first cell shows
    public int snappedSide;     // -1 / +1 when it broke through on its left / right end
    public float push;          // -1..1, how far a loose brick was knocked towards -z / +z
    public int seed;

    public bool IsConcrete => kind == BrickKind.Lintel || kind == BrickKind.Sill;
}

public struct BrickStrength
{
    public float health;
    public float concreteStrength;  // health multiplier of lintels and sills
    public float looseRatio;        // share of the health from which a brick is knocked loose
    public float jitter;            // random share of the damage per brick
    public float snapRatio;         // bricks broken with at most this ratio can snap in half
    public float snapChance;
}

// Bond and structure of a brick wall: half-brick cells in courses, indexed row-major from the bottom-left. A brick
// stands while it rests on at least half a brick below it, so masonry over a hole steps in to an arch; a lintel
// needs a standing bearing on both sides. Plain C# so it runs without the engine.
public sealed class BrickWallGrid
{
    public const float CellWidth = 0.1f;            // m, half a brick with its joint
    public const float CourseHeight = 0.0675f;
    public const float Depth = 0.09f;
    public const float Joint = 0.01f;
    public const int StretcherSlots = 48;
    public const int BatSlots = 16;
    public const int ClumpCourses = 3;

    public const int Opening = -1;
    public const int Interlock = -2;
    public const int Broken = -3;

    private const int LintelBearing = 2;            // cells on each side
    private const int LintelCourses = 2;
    private const int SillBearing = 1;

    public readonly int Columns;
    public readonly int Rows;

    private readonly int[] cells;                   // unit index, or one of the constants above
    private readonly bool[] marked;
    private readonly BrickUnit[] units;
    private readonly List<int> unsupported = new List<int>();
    private readonly Random random;
    private readonly bool[] resting;

    public int UnitCount => units.Length;
    public int StandingCount { get; private set; }

    public BrickWallGrid(float length, float height, IReadOnlyList<BrickOpening> openings, BrickEnd left, BrickEnd right, bool shiftedBond, int seed)
    {
        Columns = ColumnsIn(length);
        Rows = RowsIn(height);
        cells = new int[Columns * Rows];
        marked = new bool[cells.Length];
        random = new Random(seed);

        for (int i = 0; i < cells.Length; i++) cells[i] = Broken;
        var laid = new List<BrickUnit>(cells.Length / 2 + Rows);
        if (openings != null)
        {
            for (int i = 0; i < openings.Count; i++) CutOpening(openings[i], laid);
        }
        for (int row = 0; row < Rows; row++) LayCourse(row, ((row & 1) == 1) != shiftedBond, left, right, laid);

        laid.Sort((a, b) => a.row != b.row ? a.row.CompareTo(b.row) : a.column.CompareTo(b.column));
        units = laid.ToArray();
        for (int i = 0; i < units.Length; i++) Fill(units[i], i);
        StandingCount = units.Length;
        resting = new bool[units.Length];
    }

    public static int ColumnsIn(float length) => Math.Max(2, (int)Math.Round(length / CellWidth));
    public static int RowsIn(float height) => Math.Max(1, (int)Math.Round(height / CourseHeight));
    public int CellAt(int column, int row) => cells[row * Columns + column];
    public BrickUnit[] Units => units;

    // Damages every unit within radius of (x, y), in metres from the bottom-left, falling off linearly with the
    // distance to its nearest point. Broken-out bricks land in blown with damage = damage / health; indices of
    // bricks that were knocked loose (towards pushSide, the sign of local z) land in loosened.
    public void ApplyBlast(float x, float y, float radius, float damage, in BrickStrength strength, float pushSide, List<BrickUnit> blown, List<int> loosened)
    {
        for (int i = 0; i < units.Length; i++)
        {
            BrickUnit unit = units[i];
            if (unit.state == BrickState.Gone) continue;

            float distance = Distance(unit, x, y);
            if (distance >= radius) continue;

            float share = damage * (1f - distance / radius) / strength.health;
            if (unit.IsConcrete) share /= Math.Max(strength.concreteStrength, 0.01f);
            share *= 1f + strength.jitter * (NextFloat() * 2f - 1f);
            unit.damage += share;

            if (unit.damage < 1f)
            {
                if (unit.state == BrickState.Standing && !unit.IsConcrete && unit.damage >= strength.looseRatio)
                {
                    unit.state = BrickState.Loose;
                    unit.push = pushSide * (0.3f + 0.7f * (unit.damage - strength.looseRatio) / (1f - strength.looseRatio));
                    loosened.Add(i);
                }
                units[i] = unit;
                continue;
            }

            bool snaps = unit.kind == BrickKind.Stretcher && unit.damage <= strength.snapRatio && NextFloat() < strength.snapChance;
            if (snaps) Snap(i, unit, x, blown);
            else Remove(i, unit, blown);
        }
    }

    // Takes out one unit, e.g. a loose brick that drops
    public void Drop(int index, List<BrickUnit> fallen)
    {
        BrickUnit unit = units[index];
        if (unit.state != BrickState.Gone) Remove(index, unit, fallen);
    }

    // One step of the collapse: removes units that rest on nothing right now, each with fallChance, so what they
    // carried follows in the next step. Returns true while something is still without support.
    public bool Settle(float fallChance, List<BrickUnit> fallen)
    {
        for (int i = 0; i < units.Length; i++) resting[i] = units[i].state != BrickState.Gone && Rests(units[i]);

        unsupported.Clear();
        for (int i = 0; i < units.Length; i++)
        {
            if (units[i].state != BrickState.Gone && !resting[i] && !Hangs(units[i])) unsupported.Add(i);
        }

        for (int k = 0; k < unsupported.Count; k++)
        {
            int i = unsupported[k];
            if (NextFloat() < fallChance) Remove(i, units[i], fallen);
        }
        return unsupported.Count > 0;
    }

    // Moves a connected clump of up to maxUnits bricks, at most ClumpCourses high, from pool to clump; concrete goes alone
    public void TakeClump(List<BrickUnit> pool, int maxUnits, List<BrickUnit> clump)
    {
        clump.Clear();
        if (pool.Count == 0) return;

        Take(pool, pool.Count - 1, clump);
        if (clump[0].IsConcrete) return;

        int lowest = clump[0].row;
        int highest = lowest;
        for (int k = 0; k < clump.Count && clump.Count < maxUnits; k++)
        {
            for (int i = pool.Count - 1; i >= 0 && clump.Count < maxUnits; i--)
            {
                int row = pool[i].row;
                if (pool[i].IsConcrete || !Touches(clump[k], pool[i])) continue;
                if (Math.Max(highest, row) - Math.Min(lowest, row) >= ClumpCourses) continue;
                lowest = Math.Min(lowest, row);
                highest = Math.Max(highest, row);
                Take(pool, i, clump);
            }
        }
    }

    // Covers what is standing with as few rectangles as a greedy row-major sweep finds
    public void BuildRects(List<BrickRect> rects)
    {
        rects.Clear();
        Array.Clear(marked, 0, marked.Length);

        for (int row = 0; row < Rows; row++)
        {
            for (int column = 0; column < Columns; column++)
            {
                if (!IsFree(column, row)) continue;

                int width = 1;
                while (column + width < Columns && IsFree(column + width, row)) width++;

                int height = 1;
                while (row + height < Rows && IsRowFree(column, row + height, width)) height++;

                for (int r = row; r < row + height; r++)
                {
                    for (int c = column; c < column + width; c++) marked[r * Columns + c] = true;
                }
                rects.Add(new BrickRect { column = column, row = row, width = width, height = height });
            }
        }
    }

    // An interlocked corner cell is filled by the other wall's brick, so it counts as solid while the brick next to it stands
    public bool IsSolid(int column, int row)
    {
        int cell = CellAt(column, row);
        if (cell >= 0) return true;
        if (cell != Interlock) return false;
        return CellAt(column == 0 ? 1 : column - 1, row) >= 0;
    }

    private void CutOpening(BrickOpening opening, List<BrickUnit> laid)
    {
        int width = (int)Math.Round(opening.width / CellWidth);
        int height = (int)Math.Round(opening.height / CourseHeight);
        int left = (int)Math.Round(Columns * 0.5f + (opening.center - opening.width * 0.5f) / CellWidth);
        int bottom = Math.Max(0, (int)Math.Round(opening.bottom / CourseHeight));
        int right = Math.Min(Columns, left + width);
        int top = Math.Min(Rows, bottom + height);
        left = Math.Max(0, left);
        if (right <= left || top <= bottom) return;

        for (int row = bottom; row < top; row++)
        {
            for (int column = left; column < right; column++) cells[row * Columns + column] = Opening;
        }

        if (top < Rows)
        {
            int start = Math.Max(0, left - LintelBearing);
            int end = Math.Min(Columns, right + LintelBearing);
            AddConcrete(BrickKind.Lintel, start, top, end - start, Math.Min(LintelCourses, Rows - top), laid);
        }
        if (bottom > 0)
        {
            int start = Math.Max(0, left - SillBearing);
            int end = Math.Min(Columns, right + SillBearing);
            AddConcrete(BrickKind.Sill, start, bottom - 1, end - start, 1, laid);
        }
    }

    private void AddConcrete(BrickKind kind, int column, int row, int width, int height, List<BrickUnit> laid)
    {
        var unit = new BrickUnit { column = column, row = row, width = width, height = height, kind = kind, seed = random.Next() };
        laid.Add(unit);
        Fill(unit, laid.Count - 1);
    }

    private void LayCourse(int row, bool shifted, BrickEnd left, BrickEnd right, List<BrickUnit> laid)
    {
        int shift = shifted ? 1 : 0;
        int previousSlot = -1;
        for (int column = 0; column < Columns;)
        {
            if (CellAt(column, row) != Broken)
            {
                column++;
                continue;
            }

            bool startsBrick = ((column + shift) & 1) == 0;
            bool whole = startsBrick && column + 1 < Columns && CellAt(column + 1, row) == Broken;
            if (!whole && ((column == 0 && left == BrickEnd.Interlocked) || (column == Columns - 1 && right == BrickEnd.Interlocked)))
            {
                cells[row * Columns + column] = Interlock;
                column++;
                continue;
            }

            int slots = whole ? StretcherSlots : BatSlots;
            int slot = random.Next(slots);
            if (slot == previousSlot) slot = (slot + 1) % slots;
            previousSlot = slot;

            var unit = new BrickUnit
            {
                column = column, row = row, width = whole ? 2 : 1, height = 1,
                kind = whole ? BrickKind.Stretcher : BrickKind.Bat,
                slot = slot, seed = random.Next(),
            };
            laid.Add(unit);
            Fill(unit, laid.Count - 1);
            column += unit.width;
        }
    }

    private void Fill(in BrickUnit unit, int value)
    {
        for (int row = unit.row; row < unit.row + unit.height; row++)
        {
            for (int column = unit.column; column < unit.column + unit.width; column++) cells[row * Columns + column] = value;
        }
    }

    private void Remove(int index, BrickUnit unit, List<BrickUnit> output)
    {
        output.Add(unit);
        unit.state = BrickState.Gone;
        units[index] = unit;
        Fill(unit, Broken);
        StandingCount--;
    }

    // The half facing the blast flies, the other half stays in the wall
    private void Snap(int index, BrickUnit unit, float blastX, List<BrickUnit> blown)
    {
        bool blastOnLeft = (unit.column + 1) * CellWidth >= blastX;
        BrickUnit near = unit;
        near.kind = BrickKind.Bat;
        near.width = 1;
        BrickUnit far = near;

        near.column = blastOnLeft ? unit.column : unit.column + 1;
        near.slotCell = blastOnLeft ? 0 : 1;
        near.snappedSide = blastOnLeft ? 1 : -1;
        near.state = BrickState.Gone;
        blown.Add(near);
        cells[unit.row * Columns + near.column] = Broken;

        far.column = blastOnLeft ? unit.column + 1 : unit.column;
        far.slotCell = blastOnLeft ? 1 : 0;
        far.snappedSide = blastOnLeft ? -1 : 1;
        far.state = BrickState.Standing;
        far.damage = 0.8f;
        units[index] = far;
    }

    private bool Rests(in BrickUnit unit)
    {
        if (unit.row == 0) return true;

        switch (unit.kind)
        {
            case BrickKind.Lintel:
                int bearing = Math.Min(LintelBearing, Math.Max(1, unit.width / 2));
                return CarriedCells(unit.column, bearing, unit.row) > 0
                    && CarriedCells(unit.column + unit.width - bearing, bearing, unit.row) > 0;
            case BrickKind.Sill:
                return CarriedCells(unit.column, unit.width, unit.row) * 3 >= unit.width;
            default:
                return CarriedCells(unit.column, unit.width, unit.row) > 0;
        }
    }

    private int CarriedCells(int column, int width, int row)
    {
        int carried = 0;
        for (int c = column; c < column + width; c++)
        {
            if (CellAt(c, row - 1) >= 0) carried++;
        }
        return carried;
    }

    // A single brick stays wedged between two neighbours that rest on something
    private bool Hangs(in BrickUnit unit)
    {
        if (unit.IsConcrete || unit.state != BrickState.Standing) return false;
        return IsRestingAt(unit.column - 1, unit.row) && IsRestingAt(unit.column + unit.width, unit.row);
    }

    private bool IsRestingAt(int column, int row)
    {
        if (column < 0 || column >= Columns) return false;
        int cell = CellAt(column, row);
        return cell >= 0 && resting[cell];
    }

    private static void Take(List<BrickUnit> pool, int index, List<BrickUnit> clump)
    {
        clump.Add(pool[index]);
        pool[index] = pool[pool.Count - 1];
        pool.RemoveAt(pool.Count - 1);
    }

    private static bool Touches(in BrickUnit a, in BrickUnit b)
    {
        bool sharesCourse = a.row < b.row + b.height && b.row < a.row + a.height;
        bool sharesColumn = a.column < b.column + b.width && b.column < a.column + a.width;
        if (sharesCourse) return a.column + a.width == b.column || b.column + b.width == a.column;
        return sharesColumn && (a.row + a.height == b.row || b.row + b.height == a.row);
    }

    private static float Distance(in BrickUnit unit, float x, float y)
    {
        float dx = Math.Max(Math.Max(unit.column * CellWidth - x, x - (unit.column + unit.width) * CellWidth), 0f);
        float dy = Math.Max(Math.Max(unit.row * CourseHeight - y, y - (unit.row + unit.height) * CourseHeight), 0f);
        return (float)Math.Sqrt(dx * dx + dy * dy);
    }

    private bool IsFree(int column, int row) => !marked[row * Columns + column] && IsSolid(column, row);

    private bool IsRowFree(int column, int row, int width)
    {
        for (int c = column; c < column + width; c++)
        {
            if (!IsFree(c, row)) return false;
        }
        return true;
    }

    private float NextFloat() => (float)random.NextDouble();
}
