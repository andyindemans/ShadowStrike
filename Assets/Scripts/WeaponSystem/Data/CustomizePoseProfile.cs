using UnityEngine;

// Per-weapon attachment-menu pose tunables. Embedded inline on WeaponData (mirrors SlidePoseProfile).
[System.Serializable]
public struct CustomizePoseProfile
{
    //Static offsets (CustomizeRig local space) #====#
    public Vector3 positionOffset;          // viewmodel translation while the attachment menu is open
    public Vector3 rotationOffset;          // Euler degrees; -y swings the muzzle left, across the view
    public Vector3 tiltPivot;               // point the rotation pivots around (roughly the grip)

    //Lerp #=================================#
    public float lerpSpeed;                 // 1/sec exponential decay rate (in and out)

    public static CustomizePoseProfile Default => new CustomizePoseProfile
    {
        positionOffset = new Vector3(-0.05f, 0.04f, 0.1f),
        rotationOffset = new Vector3(-10f, -50f, -15f),
        tiltPivot = new Vector3(0.15f, -0.2f, 0.45f),
        lerpSpeed = 10f,
    };
}
