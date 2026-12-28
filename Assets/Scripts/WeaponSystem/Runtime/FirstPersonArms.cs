using System;
using UnityEngine;

// Solves both first-person arms onto the hand targets of the weapon they are nested in.
// The targets are animated by the weapon prefab's Animator; this is the only writer of the
// arm bone transforms. Shoulders are anchored in camera space, so the elbows bend as the
// weapon moves under recoil, ADS and sprint poses.
[DefaultExecutionOrder(100)]
public class FirstPersonArms : MonoBehaviour
{
    public const string RightHandTargetName = "RightHandTarget";
    public const string LeftHandTargetName  = "LeftHandTarget";

    private const float MaxReachFraction = 0.98f;
    private const float MinReachMargin = 0.01f;

    [Serializable]
    public struct Arm
    {
        public Transform upperArm;
        public Transform forearm;         // child of upperArm, offset along its +z by the upper arm length
        public Transform hand;            // child of forearm, offset along its +z by the forearm length
        public Transform target;          // wrist pose: +z toward the knuckles, +y back of the hand
        public Vector3 shoulderOffset;    // in shoulderSpace
        public Vector3 elbowHint;         // direction in shoulderSpace the elbow bends toward
    }

    //Refs #=======================#
    public Transform shoulderSpace;

    //Config #=====================#
    public Arm right = new Arm { shoulderOffset = new Vector3(0.2f, -0.25f, -0.1f), elbowHint = new Vector3(0.6f, -1f, 0f) };
    public Arm left  = new Arm { shoulderOffset = new Vector3(-0.2f, -0.25f, -0.1f), elbowHint = new Vector3(-0.6f, -1f, 0f) };

    private void Awake()
    {
        if (shoulderSpace == null)
        {
            var viewCamera = GetComponentInParent<Camera>();
            shoulderSpace = viewCamera != null ? viewCamera.transform : transform;
        }

        var weapon = GetComponentInParent<Weapon>();
        Transform targetRoot = weapon != null ? weapon.transform : transform.parent;
        ResolveTarget(ref right, targetRoot, RightHandTargetName);
        ResolveTarget(ref left, targetRoot, LeftHandTargetName);
    }

    private void LateUpdate()
    {
        Solve(right);
        Solve(left);
    }

    private static void ResolveTarget(ref Arm arm, Transform targetRoot, string targetName)
    {
        if (arm.target == null && targetRoot != null) arm.target = targetRoot.Find(targetName);
        if (arm.target == null && arm.upperArm != null) arm.upperArm.gameObject.SetActive(false);
    }

    private void Solve(in Arm arm)
    {
        if (arm.target == null || arm.upperArm == null || arm.forearm == null || arm.hand == null) return;

        float upperLength = arm.forearm.localPosition.z;
        float forearmLength = arm.hand.localPosition.z;

        Vector3 wrist = arm.target.position;
        Vector3 shoulder = shoulderSpace.TransformPoint(arm.shoulderOffset);
        Vector3 toWrist = wrist - shoulder;
        float distance = toWrist.magnitude;
        if (distance < 0.0001f) return;

        //The shoulder is off-screen, so it slides along the reach line instead of the wrist leaving its target
        Vector3 direction = toWrist / distance;
        float minReach = Mathf.Abs(upperLength - forearmLength) + MinReachMargin;
        float maxReach = (upperLength + forearmLength) * MaxReachFraction;
        float reach = Mathf.Clamp(distance, minReach, maxReach);
        shoulder = wrist - direction * reach;

        float alongReach = (upperLength * upperLength - forearmLength * forearmLength + reach * reach) / (2f * reach);
        float elbowOffset = Mathf.Sqrt(Mathf.Max(0f, upperLength * upperLength - alongReach * alongReach));
        Vector3 bend = Vector3.ProjectOnPlane(shoulderSpace.TransformDirection(arm.elbowHint), direction).normalized;
        Vector3 elbow = shoulder + direction * alongReach + bend * elbowOffset;

        arm.upperArm.SetPositionAndRotation(shoulder, Quaternion.LookRotation(elbow - shoulder, bend));
        arm.forearm.rotation = Quaternion.LookRotation(wrist - elbow, arm.target.up);
        arm.hand.rotation = arm.target.rotation;
    }
}
