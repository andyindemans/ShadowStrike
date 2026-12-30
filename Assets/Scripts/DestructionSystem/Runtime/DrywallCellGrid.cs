using System;
using System.Collections.Generic;

[Flags]
public enum DrywallEdges
{
    None = 0,
    Left = 1,
    Right = 2,
    Bottom = 4,
    Top = 8,
    All = Left | Right | Bottom | Top,
}

public struct DrywallCellRect
{
    public int column;
    public int row;
    public int width;
    public int height;
}

// Structural state of a drywall panel: a grid of cells with accumulated damage, indexed row-major from the
// bottom-left. A cell stays up while a chain of intact cells links it to an anchored one (screwed to the frame).
// Plain C# so it runs without the engine.
public sealed class DrywallCellGrid
{
    public readonly int Columns;
    public readonly int Rows;
    public readonly float CellWidth;
    public readonly float CellHeight;

    private readonly float[] damage;
    private readonly bool[] broken;
    private readonly bool[] anchored;
    private readonly bool[] marked;
    private readonly int[] queue;
    private readonly bool hasAnchors;
    private readonly Random random = new Random();

    public int Count => broken.Length;
    public int IntactCount { get; private set; }

    public DrywallCellGrid(float width, float height, float cellSize, DrywallEdges anchoredEdges, float studSpacing)
    {
        Columns = Math.Max(1, (int)Math.Round(width / cellSize));
        Rows = Math.Max(1, (int)Math.Round(height / cellSize));
        CellWidth = width / Columns;
        CellHeight = height / Rows;

        int count = Columns * Rows;
        damage = new float[count];
        broken = new bool[count];
        anchored = new bool[count];
        marked = new bool[count];
        queue = new int[count];
        IntactCount = count;

        hasAnchors = MarkAnchors(anchoredEdges, studSpacing);
    }

    public int Index(int column, int row) => row * Columns + column;
    public bool IsBroken(int index) => broken[index];
    public bool IsAnchored(int index) => anchored[index];
    public float CenterX(int index) => (index % Columns + 0.5f) * CellWidth;
    public float CenterY(int index) => (index / Columns + 0.5f) * CellHeight;

    // True when a 4-neighbour inside the panel is intact, i.e. the cell lies on the rim of a hole
    public bool HasIntactNeighbour(int index)
    {
        int column = index % Columns;
        int row = index / Columns;
        return (column > 0 && !broken[index - 1])
            || (column < Columns - 1 && !broken[index + 1])
            || (row > 0 && !broken[index - Columns])
            || (row < Rows - 1 && !broken[index + Columns]);
    }

    // Damages every intact cell within radius of (x, y), in metres from the bottom-left, falling off linearly
    // with the distance to the cell's nearest point, so the cell under the hit always takes the full amount.
    // jitter scales each cell's share by a random factor in [1 - jitter, 1 + jitter] for a ragged edge.
    public void ApplyDamage(float x, float y, float radius, float amount, float health, List<int> newlyBroken, float jitter = 0f)
    {
        int c0 = ClampColumn((int)Math.Floor((x - radius) / CellWidth));
        int c1 = ClampColumn((int)Math.Floor((x + radius) / CellWidth));
        int r0 = ClampRow((int)Math.Floor((y - radius) / CellHeight));
        int r1 = ClampRow((int)Math.Floor((y + radius) / CellHeight));

        for (int row = r0; row <= r1; row++)
        {
            for (int column = c0; column <= c1; column++)
            {
                int i = Index(column, row);
                if (broken[i]) continue;

                float dx = Math.Max(Math.Max(column * CellWidth - x, x - (column + 1) * CellWidth), 0f);
                float dy = Math.Max(Math.Max(row * CellHeight - y, y - (row + 1) * CellHeight), 0f);
                float distance = (float)Math.Sqrt(dx * dx + dy * dy);
                if (distance >= radius) continue;

                float share = amount * (1f - distance / radius);
                if (jitter > 0f) share *= 1f + jitter * ((float)random.NextDouble() * 2f - 1f);
                damage[i] += share;
                if (damage[i] >= health) Break(i, newlyBroken);
            }
        }
    }

    // Breaks every intact cell that no longer has a path of intact cells to an anchored one.
    // Without any anchors the panel is treated as free-standing and nothing falls out.
    public void DetachUnsupported(List<int> detached)
    {
        if (!hasAnchors) return;

        Array.Clear(marked, 0, marked.Length);
        int head = 0;
        int tail = 0;
        for (int i = 0; i < broken.Length; i++)
        {
            if (broken[i] || !anchored[i]) continue;
            marked[i] = true;
            queue[tail++] = i;
        }

        while (head < tail)
        {
            int i = queue[head++];
            int column = i % Columns;
            int row = i / Columns;
            if (column > 0) Reach(i - 1, ref tail);
            if (column < Columns - 1) Reach(i + 1, ref tail);
            if (row > 0) Reach(i - Columns, ref tail);
            if (row < Rows - 1) Reach(i + Columns, ref tail);
        }

        for (int i = 0; i < broken.Length; i++)
        {
            if (!broken[i] && !marked[i]) Break(i, detached);
        }
    }

    // Covers the intact cells with as few rectangles as a greedy row-major sweep finds.
    public void BuildRects(List<DrywallCellRect> rects)
    {
        rects.Clear();
        Array.Clear(marked, 0, marked.Length);

        for (int row = 0; row < Rows; row++)
        {
            for (int column = 0; column < Columns; column++)
            {
                if (!IsFree(Index(column, row))) continue;

                int width = 1;
                while (column + width < Columns && IsFree(Index(column + width, row))) width++;

                int height = 1;
                while (row + height < Rows && IsRowFree(column, row + height, width)) height++;

                for (int r = row; r < row + height; r++)
                {
                    for (int c = column; c < column + width; c++) marked[Index(c, r)] = true;
                }
                rects.Add(new DrywallCellRect { column = column, row = row, width = width, height = height });
            }
        }
    }

    private bool MarkAnchors(DrywallEdges edges, float studSpacing)
    {
        bool any = false;
        for (int row = 0; row < Rows; row++)
        {
            for (int column = 0; column < Columns; column++)
            {
                bool onEdge = ((edges & DrywallEdges.Left) != 0 && column == 0)
                    || ((edges & DrywallEdges.Right) != 0 && column == Columns - 1)
                    || ((edges & DrywallEdges.Bottom) != 0 && row == 0)
                    || ((edges & DrywallEdges.Top) != 0 && row == Rows - 1);
                anchored[Index(column, row)] = onEdge;
                any |= onEdge;
            }
        }

        if (studSpacing <= 0f) return any;

        float width = Columns * CellWidth;
        for (int k = 0; k * studSpacing <= width + 1e-4f; k++)
        {
            int column = ClampColumn((int)Math.Floor(k * studSpacing / CellWidth + 1e-4f));
            for (int row = 0; row < Rows; row++) anchored[Index(column, row)] = true;
            any = true;
        }
        return any;
    }

    private void Break(int index, List<int> output)
    {
        broken[index] = true;
        IntactCount--;
        output.Add(index);
    }

    private void Reach(int index, ref int tail)
    {
        if (broken[index] || marked[index]) return;
        marked[index] = true;
        queue[tail++] = index;
    }

    private bool IsFree(int index) => !broken[index] && !marked[index];

    private bool IsRowFree(int column, int row, int width)
    {
        for (int c = column; c < column + width; c++)
        {
            if (!IsFree(Index(c, row))) return false;
        }
        return true;
    }

    private int ClampColumn(int column) => Math.Min(Math.Max(column, 0), Columns - 1);
    private int ClampRow(int row) => Math.Min(Math.Max(row, 0), Rows - 1);
}
