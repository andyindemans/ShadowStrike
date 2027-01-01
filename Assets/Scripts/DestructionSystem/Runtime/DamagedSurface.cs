using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// The _DAMAGED copy of a wall material. Untouched walls draw with the plain material, which is cheaper and batches;
// a wall switches to this copy on its first hit. One copy per material, made when it is first needed.
public static class DamagedSurface
{
    private static readonly Dictionary<Material, Material> copies = new Dictionary<Material, Material>();

    public static Material Of(Material intact, RenderQueue queue)
    {
        if (copies.TryGetValue(intact, out Material copy) && copy != null) return copy;

        copy = new Material(intact) { name = intact.name + " (Damaged)", renderQueue = (int)queue };
        copy.EnableKeyword("_DAMAGED");
        copies[intact] = copy;
        return copy;
    }
}
