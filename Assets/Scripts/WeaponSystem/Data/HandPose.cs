using System;
using UnityEngine;

// Finger pose of one gloved hand, plus where the wrist sits relative to its hand target.
// Written for the right hand; FirstPersonArms mirrors it for the left.
[CreateAssetMenu(fileName = "HandPose", menuName = "ShadowStrike/Weapons/Hand Pose")]
public class HandPose : ScriptableObject
{
    public const int FingerCount = 5;
    public const int JointCount = 3;

    [Serializable]
    public struct Finger
    {
        public Vector3 bend;      // degrees at each joint, knuckle to tip
        public float spread;      // degrees sideways at the knuckle, + = toward the thumb side
    }

    public Vector3 wristOffset;   // m, in the hand target's space
    public Vector3 wristEuler;    // degrees, in the hand target's space

    public Finger thumb;
    public float thumbRoll;       // degrees about the thumb, turning its pad toward the palm
    public Finger index;
    public Finger middle;
    public Finger ring;
    public Finger pinky;

    public Finger GetFinger(int i)
    {
        switch (i)
        {
            case 0: return thumb;
            case 1: return index;
            case 2: return middle;
            case 3: return ring;
            default: return pinky;
        }
    }
}
