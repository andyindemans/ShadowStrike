using UnityEngine;

// One hand on a weapon: the transform is its wrist (+z toward the knuckles, +y back of the hand), the shape its fingers.
// The prefab's values are the idle hold. Reload clips key both, and Write Defaults brings the hold back.
[DisallowMultipleComponent]
public class HandTarget : MonoBehaviour
{
    public HandShape shape;
}
