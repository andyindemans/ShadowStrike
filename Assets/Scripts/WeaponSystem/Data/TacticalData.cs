using UnityEngine;

[CreateAssetMenu(fileName = "TacticalData", menuName = "ShadowStrike/Weapons/Tactical")]
public class TacticalData : ScriptableObject
{
    //Identity #===================#
    public string id;
    public string displayName;

    //Throw #======================#
    public StickyBomb prefab;
    public int maxCarried = 3;
    public float throwRange = 5f;                  // m, furthest point the throw aims at
}
