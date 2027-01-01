using System.Collections.Generic;
using System.Text;
using UnityEngine;

// Mesh and collider cover that untouched brick walls of the same measures share, so that they are built once and draw
// instanced. Walls with other measures, openings or ends get their own; each comes in a few brick patterns.
public sealed class BrickWallShape
{
    private const int Patterns = 4;

    private static readonly Dictionary<string, BrickWallShape> shapes = new Dictionary<string, BrickWallShape>();
    private static readonly List<BrickScorch> unburnt = new List<BrickScorch>();

    public readonly Mesh Mesh = new Mesh { name = "BrickWall (Shared)" };
    public readonly List<BrickRect> Rects = new List<BrickRect>();

    private readonly string key;
    private int users;

    private BrickWallShape(string key) => this.key = key;

    public static int SeedAt(Vector3 position, float length)
    {
        int place = Mathf.RoundToInt(position.x * 13f + position.z * 131f) ^ Mathf.RoundToInt(length * 100f);
        return (int)(unchecked((uint)place * 2654435761u) >> 16) % Patterns + 1;
    }

    public static BrickWallShape Take(BrickWall wall, int seed)
    {
        string key = Key(wall, seed);
        if (!shapes.TryGetValue(key, out BrickWallShape shape))
        {
            shape = new BrickWallShape(key);
            BrickWallGrid grid = wall.LayGrid(seed);
            new BrickWallMesh(grid, wall.leftEnd, wall.rightEnd).Rebuild(shape.Mesh, unburnt, 0f, 0f);
            shape.Mesh.UploadMeshData(true);
            grid.BuildRects(shape.Rects);
            shapes.Add(key, shape);
        }
        shape.users++;
        return shape;
    }

    public void Release()
    {
        if (--users > 0) return;
        shapes.Remove(key);
        Object.Destroy(Mesh);
    }

    private static string Key(BrickWall wall, int seed)
    {
        var text = new StringBuilder(64);
        text.Append(Mathf.RoundToInt(wall.length * 1000f)).Append('x').Append(Mathf.RoundToInt(wall.height * 10000f));
        text.Append(wall.leftEnd).Append(wall.rightEnd).Append(wall.shiftedBond).Append(seed);
        if (wall.openings == null) return text.ToString();
        foreach (BrickOpening o in wall.openings) text.Append('|').Append(o.center).Append(' ').Append(o.bottom).Append(' ').Append(o.width).Append(' ').Append(o.height);
        return text.ToString();
    }
}
