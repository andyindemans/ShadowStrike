using System;
using UnityEngine;

// Fingers of one gloved hand. Written for the right hand; FirstPersonArms mirrors it for the left.
[Serializable]
public struct HandShape
{
    public const int FingerCount = 5;
    public const int JointCount = 3;

    [Serializable]
    public struct Finger
    {
        public Vector3 bend;      // degrees at each joint, knuckle to tip
        public float spread;      // degrees sideways at the knuckle, + = toward the thumb side

        public static Finger Lerp(in Finger a, in Finger b, float t)
        {
            return new Finger { bend = Vector3.Lerp(a.bend, b.bend, t), spread = Mathf.Lerp(a.spread, b.spread, t) };
        }
    }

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

    public static HandShape Lerp(in HandShape a, in HandShape b, float t)
    {
        return new HandShape
        {
            thumb = Finger.Lerp(a.thumb, b.thumb, t),
            thumbRoll = Mathf.Lerp(a.thumbRoll, b.thumbRoll, t),
            index = Finger.Lerp(a.index, b.index, t),
            middle = Finger.Lerp(a.middle, b.middle, t),
            ring = Finger.Lerp(a.ring, b.ring, t),
            pinky = Finger.Lerp(a.pinky, b.pinky, t),
        };
    }
}

// A finger pose that is not tied to a weapon, for the ILeftHandDrivers.
[CreateAssetMenu(fileName = "HandPose", menuName = "ShadowStrike/Weapons/Hand Pose")]
public class HandPose : ScriptableObject
{
    public HandShape shape;
}
