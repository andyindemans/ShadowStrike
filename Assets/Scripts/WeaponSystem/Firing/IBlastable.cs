using UnityEngine;

// Surfaces an explosion breaks open (e.g. drywall). Explosives call this instead of IDamageable on them.
public interface IBlastable
{
    void TakeBlast(Vector3 center, float radius, float damage, Transform source);
}
