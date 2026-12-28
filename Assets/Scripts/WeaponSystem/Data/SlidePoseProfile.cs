using UnityEngine;

// Per-weapon slide pose tunables. Embedded inline on WeaponData (mirrors SprintPoseProfile).
[System.Serializable]
public struct SlidePoseProfile
{
    //Static offsets (SlideRig local space) #====#
    public Vector3 slidePositionOffset;     // viewmodel translation while sliding
    public Vector3 slideRotationOffset;     // Euler degrees; +z cants the weapon top to the left
    public Vector3 tiltPivot;               // point the rotation pivots around (roughly the grip)

    //Lerp #=================================#
    public float lerpSpeed;                 // 1/sec exponential decay rate (in and out)

    public static SlidePoseProfile Default => new SlidePoseProfile
    {
        slidePositionOffset = new Vector3(-0.03f, -0.02f, -0.04f),
        slideRotationOffset = new Vector3(0f, 0f, 25f),
        tiltPivot = new Vector3(0.15f, -0.2f, 0.45f),
        lerpSpeed = 10f,
    };
}
