using System;

// Raised whenever a wall's collision changed, for whatever depends on the shape of the level (the NavMesh).
public static class Destruction
{
    public static event Action OnStructureChanged;

    public static void RaiseStructureChanged() => OnStructureChanged?.Invoke();
}
