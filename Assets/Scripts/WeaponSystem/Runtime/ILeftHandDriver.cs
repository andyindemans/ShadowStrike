using UnityEngine;

// Something on the player that takes the left hand off the gun for a while. FirstPersonArms blends the left wrist
// from the weapon's hand target onto LeftHandTarget by LeftHandWeight.
public interface ILeftHandDriver
{
    float LeftHandWeight { get; }
    Transform LeftHandTarget { get; }
    HandPose LeftHandPose { get; }
}
