using System.Collections.Generic;
using UnityEngine;

// The mesh of one brick wall, kept in blocks of cells so that breaking bricks only rebuilds the blocks around them.
public sealed class BrickWallMesh
{
    private const int BlockSize = 10;               // cells

    private static readonly BrickMeshBuilder builder = new BrickMeshBuilder();

    private class Block
    {
        public readonly BrickQuads brick = new BrickQuads(BlockSize * BlockSize * 8);
        public readonly BrickQuads concrete = new BrickQuads(0);
        public bool dirty = true;
    }

    private readonly BrickWallGrid grid;
    private readonly BrickView view = new BrickView();
    private readonly Block[] blocks;
    private readonly int blockColumns;
    private readonly int blockRows;

    public BrickWallMesh(BrickWallGrid grid, BrickEnd left, BrickEnd right)
    {
        this.grid = grid;
        blockColumns = (grid.Columns + BlockSize - 1) / BlockSize;
        blockRows = (grid.Rows + BlockSize - 1) / BlockSize;
        blocks = new Block[blockColumns * blockRows];
        for (int i = 0; i < blocks.Length; i++) blocks[i] = new Block();

        view.units = grid.Units;
        view.origin = new Vector2(-grid.Columns * BrickWallGrid.CellWidth * 0.5f, 0f);
        view.Resize(grid.Columns, grid.Rows, BrickView.Edge);
        for (int row = 0; row < grid.Rows; row++)
        {
            view[-1, row] = left == BrickEnd.Flush ? BrickView.Edge : BrickView.Cut;
            view[grid.Columns, row] = right == BrickEnd.Flush ? BrickView.Edge : BrickView.Cut;
            for (int column = 0; column < grid.Columns; column++) view[column, row] = ViewCode(grid.CellAt(column, row));
        }
        for (int column = -1; column <= grid.Columns; column++) view[column, -1] = BrickView.Hidden;
    }

    // Marks the blocks that show the given metres of the wall, or what borders on them
    public void MarkDirty(Vector2 min, Vector2 max)
    {
        int c0 = Mathf.Max(0, Mathf.FloorToInt(min.x / BrickWallGrid.CellWidth) - 1);
        int c1 = Mathf.Min(grid.Columns - 1, Mathf.FloorToInt(max.x / BrickWallGrid.CellWidth) + 1);
        int r0 = Mathf.Max(0, Mathf.FloorToInt(min.y / BrickWallGrid.CourseHeight) - 1);
        int r1 = Mathf.Min(grid.Rows - 1, Mathf.FloorToInt(max.y / BrickWallGrid.CourseHeight) + 1);
        MarkCells(c0, r0, c1, r1);
    }

    public void MarkDirty(in BrickUnit unit)
    {
        MarkCells(Mathf.Max(0, unit.column - 1), Mathf.Max(0, unit.row - 1),
            Mathf.Min(grid.Columns - 1, unit.column + unit.width), Mathf.Min(grid.Rows - 1, unit.row + unit.height));
    }

    public void Rebuild(Mesh mesh, List<BrickScorch> scorches, float looseOffset, float looseAngle)
    {
        for (int i = 0; i < blocks.Length; i++)
        {
            if (blocks[i].dirty) RefreshView(i);
        }

        int brickCount = 0, concreteCount = 0;
        for (int i = 0; i < blocks.Length; i++)
        {
            Block block = blocks[i];
            if (block.dirty)
            {
                block.dirty = false;
                Bounds(i, out int column, out int row, out int width, out int height);
                builder.Begin(view, block.brick, block.concrete, scorches, looseOffset, looseAngle);
                builder.EmitCells(column, row, width, height);
            }
            brickCount += block.brick.count;
            concreteCount += block.concrete.count;
        }

        Vector3 size = new Vector3(grid.Columns * BrickWallGrid.CellWidth, grid.Rows * BrickWallGrid.CourseHeight, BrickMeshBuilder.MaxDepth);
        BrickMeshBuilder.BeginUpload(mesh, brickCount, concreteCount, new Bounds(new Vector3(0f, size.y * 0.5f, 0f), size));
        int start = 0;
        for (int i = 0; i < blocks.Length; i++) start = BrickMeshBuilder.UploadQuads(mesh, blocks[i].brick, start);
        for (int i = 0; i < blocks.Length; i++) start = BrickMeshBuilder.UploadQuads(mesh, blocks[i].concrete, start);
    }

    private void MarkCells(int c0, int r0, int c1, int r1)
    {
        for (int r = r0 / BlockSize; r <= r1 / BlockSize; r++)
        {
            for (int c = c0 / BlockSize; c <= c1 / BlockSize; c++) blocks[r * blockColumns + c].dirty = true;
        }
    }

    private void Bounds(int block, out int column, out int row, out int width, out int height)
    {
        column = block % blockColumns * BlockSize;
        row = block / blockColumns * BlockSize;
        width = Mathf.Min(BlockSize, grid.Columns - column);
        height = Mathf.Min(BlockSize, grid.Rows - row);
    }

    private void RefreshView(int block)
    {
        Bounds(block, out int column, out int row, out int width, out int height);
        for (int r = row; r < row + height; r++)
        {
            for (int c = column; c < column + width; c++) view[c, r] = ViewCode(grid.CellAt(c, r));
        }
    }

    private static int ViewCode(int cell)
    {
        switch (cell)
        {
            case BrickWallGrid.Opening: return BrickView.Cut;
            case BrickWallGrid.Interlock: return BrickView.Gap;
            case BrickWallGrid.Broken: return BrickView.Broken;
            default: return cell;
        }
    }
}
