using System;
using UnityEngine;

// Solves both first-person arms onto the hand targets of the weapon they are nested in and poses the fingers.
// The targets hold the wrist and the fingers and are animated by the weapon prefab's Animator; this is the only
// writer of the arm bone transforms. Shoulders are anchored in camera space, so the elbows bend as the
// weapon moves under recoil, ADS and sprint poses. While an ILeftHandDriver on the player (a tactical
// throw, a vault) has weight, the left hand blends from the weapon's target to that driver's.
[DefaultExecutionOrder(100)]
public class FirstPersonArms : MonoBehaviour
{
    public const string RightHandTargetName = "RightHandTarget";
    public const string LeftHandTargetName  = "LeftHandTarget";

    private const float MaxReachFraction = 0.98f;
    private const float MinReachMargin = 0.01f;
    private const int IndexFinger = 1;
    private const float VaultElbowRate = 1.6f;      // above 1 the elbow is out before the middle of the vault

    // Bones at rest: straight forward along +z, back of the hand up, elbow point outward.
    [Serializable]
    public struct Arm
    {
        public Transform upperArm;
        public Transform forearm;         // child of upperArm, offset along its +z by the upper arm length
        public Transform forearmTwist;    // child of forearm, takes part of the wrist's roll
        public Transform hand;            // child of forearm, offset along its +z by the forearm length
        public Transform[] fingers;       // thumb, index, middle, ring, pinky; knuckle to tip
        public Renderer mesh;
        public HandTarget target;
        public Vector3 shoulderOffset;    // in shoulderSpace
        public Vector3 elbowHint;         // direction in shoulderSpace the elbow bends toward
    }

    //Refs #=======================#
    public Transform shoulderSpace;
    public Weapon weapon;

    //Config #=====================#
    public Arm right = new Arm { shoulderOffset = new Vector3(0.2f, -0.25f, -0.38f), elbowHint = new Vector3(1f, -0.3f, 0f) };
    public Arm left  = new Arm { shoulderOffset = new Vector3(-0.2f, -0.25f, -0.1f), elbowHint = new Vector3(-1f, -0.3f, 0f) };
    public Vector3 vaultElbowHint = new Vector3(1f, 0.6f, 0f);         // right elbow in a vault, clear of the legs passing under it
    [Range(0f, 1f)] public float twistShare = 0.55f;
    public float maxWristBend = 33f;                                   // degrees between forearm and hand; beyond it the elbow gives way
    public float poseSpeed = 18f;                                      // 1/s, how fast fingers change between a driver's poses
    public Vector3 triggerPull = new Vector3(3f, 12f, 10f);            // degrees added to the index finger on a shot
    public float triggerReleaseSpeed = 16f;

    //Runtime #====================#
    private ILeftHandDriver[] leftDrivers = Array.Empty<ILeftHandDriver>();
    private Parkour parkour;
    private Quaternion[] rightRest;
    private Quaternion[] leftRest;
    private HandShape driverShape;
    private bool driverActive;
    private float trigger;

    private void Awake()
    {
        if (shoulderSpace == null)
        {
            var viewCamera = GetComponentInParent<Camera>();
            shoulderSpace = viewCamera != null ? viewCamera.transform : transform;
        }

        if (weapon == null) weapon = GetComponentInParent<Weapon>();
        Transform targetRoot = weapon != null ? weapon.transform : transform.parent;
        ResolveTarget(ref right, targetRoot, RightHandTargetName);
        ResolveTarget(ref left, targetRoot, LeftHandTargetName);
        rightRest = RestRotations(right);
        leftRest = RestRotations(left);

        var movement = GetComponentInParent<Movement>();
        if (movement == null) movement = FindAnyObjectByType<Movement>();
        if (movement == null) return;

        leftDrivers = movement.GetComponents<ILeftHandDriver>();
        parkour = movement.GetComponent<Parkour>();
    }

    private void OnEnable()
    {
        trigger = 0f;
        driverActive = false;
        if (weapon != null) weapon.OnFired += PullTrigger;
    }

    private void OnDisable()
    {
        if (weapon != null) weapon.OnFired -= PullTrigger;
    }

    private void LateUpdate()
    {
        trigger *= Mathf.Exp(-triggerReleaseSpeed * Time.deltaTime);

        if (right.target != null)
        {
            PoseFingers(right, rightRest, right.target.shape, 1f, trigger);
            Solve(right, WristOf(right.target.transform), RightElbowHint(), 1f);
        }
        if (left.target != null) SolveLeft();
    }

    private void PullTrigger()
    {
        trigger = 1f;
    }

    private void SolveLeft()
    {
        HandShape shape = left.target.shape;
        Pose wrist = WristOf(left.target.transform);
        ILeftHandDriver driver = ActiveLeftDriver();
        if (driver != null)
        {
            float weight = driver.LeftHandWeight;
            Transform target = driver.LeftHandTarget;
            wrist.position = Vector3.Lerp(wrist.position, target.position, weight);
            wrist.rotation = Quaternion.Slerp(wrist.rotation, target.rotation, weight);

            if (driver.LeftHandPose != null)
            {
                float change = driverActive ? 1f - Mathf.Exp(-poseSpeed * Time.deltaTime) : 1f;
                driverShape = HandShape.Lerp(driverShape, driver.LeftHandPose.shape, change);
                shape = HandShape.Lerp(shape, driverShape, weight);
            }
        }
        driverActive = driver != null;

        PoseFingers(left, leftRest, shape, -1f, 0f);
        Solve(left, wrist, left.elbowHint, -1f);
    }

    private ILeftHandDriver ActiveLeftDriver()
    {
        for (int i = 0; i < leftDrivers.Length; i++)
        {
            if (leftDrivers[i].LeftHandWeight > 0f && leftDrivers[i].LeftHandTarget != null) return leftDrivers[i];
        }
        return null;
    }

    private Vector3 RightElbowHint()
    {
        if (parkour == null || !parkour.isVaulting) return right.elbowHint;

        float lift = Mathf.Clamp01(Mathf.Sin(parkour.VaultProgress * Mathf.PI) * VaultElbowRate);
        return Vector3.Slerp(right.elbowHint.normalized, vaultElbowHint.normalized, lift);
    }

    private static Pose WristOf(Transform target)
    {
        return new Pose(target.position, target.rotation);
    }

    private static void ResolveTarget(ref Arm arm, Transform targetRoot, string targetName)
    {
        Transform found = arm.target == null && targetRoot != null ? targetRoot.Find(targetName) : null;
        if (found != null) arm.target = found.GetComponent<HandTarget>();
        if (arm.target == null && arm.mesh != null) arm.mesh.enabled = false;
    }

    //Fingers #====================#
    private static Quaternion[] RestRotations(in Arm arm)
    {
        int count = arm.fingers != null ? arm.fingers.Length : 0;
        var rest = new Quaternion[count];
        for (int i = 0; i < count; i++) rest[i] = arm.fingers[i].localRotation;
        return rest;
    }

    private void PoseFingers(in Arm arm, Quaternion[] rest, in HandShape shape, float side, float pull)
    {
        if (rest == null || rest.Length < HandShape.FingerCount * HandShape.JointCount) return;

        for (int f = 0; f < HandShape.FingerCount; f++)
        {
            HandShape.Finger finger = shape.GetFinger(f);
            Vector3 bend = f == IndexFinger ? finger.bend + triggerPull * pull : finger.bend;
            for (int j = 0; j < HandShape.JointCount; j++)
            {
                int i = f * HandShape.JointCount + j;
                Quaternion turn = Quaternion.Euler(bend[j], 0f, 0f);
                if (j == 0) turn = Quaternion.Euler(0f, -finger.spread * side, f == 0 ? shape.thumbRoll * side : 0f) * turn;
                arm.fingers[i].localRotation = rest[i] * turn;
            }
        }
    }

    //Arm #========================#
    private void Solve(in Arm arm, in Pose wrist, Vector3 elbowHint, float side)
    {
        if (arm.upperArm == null || arm.forearm == null || arm.hand == null) return;

        float upperLength = arm.forearm.localPosition.z;
        float forearmLength = arm.hand.localPosition.z;

        Vector3 shoulder = shoulderSpace.TransformPoint(arm.shoulderOffset);
        Vector3 toWrist = wrist.position - shoulder;
        float distance = toWrist.magnitude;
        if (distance < 0.0001f) return;

        //The shoulder is off-screen, so it slides along the reach line instead of the wrist leaving its target
        Vector3 direction = toWrist / distance;
        float minReach = Mathf.Abs(upperLength - forearmLength) + MinReachMargin;
        float maxReach = (upperLength + forearmLength) * MaxReachFraction;
        float reach = Mathf.Clamp(distance, minReach, maxReach);
        shoulder = wrist.position - direction * reach;

        float alongReach = (upperLength * upperLength - forearmLength * forearmLength + reach * reach) / (2f * reach);
        float elbowOffset = Mathf.Sqrt(Mathf.Max(0f, upperLength * upperLength - alongReach * alongReach));
        Vector3 bend = Vector3.ProjectOnPlane(shoulderSpace.TransformDirection(elbowHint), direction).normalized;
        Vector3 elbow = shoulder + direction * alongReach + bend * elbowOffset;

        //Both bones turn about the same hinge, so the sleeve does not wring at the elbow
        Vector3 hinge = Vector3.Cross(direction, bend) * side;

        Vector3 forearm = (wrist.position - elbow).normalized;
        Vector3 handForward = wrist.rotation * Vector3.forward;
        float excess = Vector3.Angle(forearm, handForward) - maxWristBend;
        if (excess > 0f)
        {
            Vector3 relaxed = Vector3.RotateTowards(forearm, handForward, excess * Mathf.Deg2Rad, 0f);
            hinge = Quaternion.FromToRotation(forearm, relaxed) * hinge;
            elbow = wrist.position - relaxed * forearmLength;
            shoulder = elbow - (elbow - shoulder).normalized * upperLength;
        }

        arm.upperArm.SetPositionAndRotation(shoulder, Quaternion.LookRotation(elbow - shoulder, hinge));
        arm.forearm.rotation = Quaternion.LookRotation(wrist.position - elbow, hinge);
        arm.hand.rotation = wrist.rotation;

        if (arm.forearmTwist != null)
        {
            arm.forearmTwist.localRotation = Quaternion.Euler(0f, 0f, RollOf(arm.hand.localRotation) * twistShare);
        }
    }

    private static float RollOf(Quaternion rotation)
    {
        return Mathf.DeltaAngle(0f, 2f * Mathf.Atan2(rotation.z, rotation.w) * Mathf.Rad2Deg);
    }
}
