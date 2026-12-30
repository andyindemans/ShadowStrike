using UnityEngine;

// Drives an AimRig transform's local pose toward the active weapon's ADSProfile when aiming,
// or, when the mounted scope model or else the weapon itself has an AimPoint, so the camera
// looks down that sight. Through a sight the head follows WeaponHolder's visual kick on a damped spring (part of it,
// with lag), so the sight kicks in view and is caught again; a soft limit keeps the sight from
// coming more than maxSightIntrusion closer than its aimed distance. Only the blend into the
// lock is smoothed at adsLerpSpeed.
//
// AimRig sits between PlayerCam and WeaponHolder so this composes with WeaponRecoil
// (which owns weaponHolder's local pose) and WeaponMotion (which owns MotionRig's
// local pose) without fighting them — each transform has a single writer.
// Runs after WeaponRecoil (Update) and WeaponMotion (LateUpdate), before FirstPersonArms (100).
[DefaultExecutionOrder(50)]
public class WeaponADSPose : MonoBehaviour
{
    //Refs #=======================#
    public PlayerInventory inventory;
    public Transform aimRig;

    //Config #=====================#
    public float recoilFollow = 0.85f;              // share of the visual kick the head follows through a sight
    public float recoilFollowStiffness = 120f;
    public float recoilFollowDampingRatio = 0.85f;
    public float maxSightIntrusion = 0.04f;         // metres the sight may come closer than its aimed distance

    //Runtime #====================#
    private Vector3 restPos;
    private Quaternion restRot;
    private bool restCached;
    private Vector3 basePos;
    private Quaternion baseRot;
    private float sightWeight;
    private Transform holder;
    private Vector3 holderRestPos;          // WeaponHolder in AimRig space, all rigs at rest
    private Quaternion holderRestRot;
    private Vector3 holderLocalRestPos;     // WeaponHolder's own local pose without recoil
    private Quaternion holderLocalRestRot;
    private bool holderCached;
    private Vector3 followPos;              // kick the head has followed, in WeaponHolder's rest frame
    private Vector3 followPosVelocity;
    private Vector3 followRotVector;        // axis * degrees
    private Vector3 followRotVelocity;
    private Weapon modelsOwner;
    private WeaponAttachmentModels activeModels;

    private void Awake()
    {
        if (inventory == null) inventory = GetComponentInParent<PlayerInventory>();
    }

    private void Start()
    {
        if (aimRig != null)
        {
            restPos = aimRig.localPosition;
            restRot = aimRig.localRotation;
            basePos = restPos;
            baseRot = restRot;
            restCached = true;
        }

        holder = inventory != null ? inventory.weaponHolder : null;
        if (aimRig != null && holder != null)
        {
            holderRestPos = aimRig.InverseTransformPoint(holder.position);
            holderRestRot = Quaternion.Inverse(aimRig.rotation) * holder.rotation;
            holderLocalRestPos = holder.localPosition;
            holderLocalRestRot = holder.localRotation;
            holderCached = true;
        }
    }

    private void LateUpdate()
    {
        if (aimRig == null || !restCached) return;

        Weapon active = inventory != null ? inventory.Active : null;
        ADSProfile profile = active != null ? active.EffectiveStats.adsProfile : default;
        bool aiming = active != null && active.IsAiming;

        Vector3 targetPos = aiming ? restPos + profile.aimPositionOffset : restPos;
        Quaternion targetRot = aiming ? restRot * Quaternion.Euler(profile.aimRotationOffset) : restRot;
        bool sighted = TryGetSightEye(active, out Vector3 eyePos, out Quaternion eyeRot);

        float t = profile.adsLerpSpeed > 0f ? 1f - Mathf.Exp(-profile.adsLerpSpeed * Time.deltaTime) : 1f;
        basePos = Vector3.Lerp(basePos, targetPos, t);
        baseRot = Quaternion.Slerp(baseRot, targetRot, t);
        sightWeight = Mathf.Lerp(sightWeight, aiming && sighted ? 1f : 0f, t);

        GetKick(out Vector3 kickPos, out Quaternion kickRot);
        FollowKick(kickPos, kickRot, Time.deltaTime);

        if (!sighted)
        {
            aimRig.localPosition = basePos;
            aimRig.localRotation = baseRot;
            return;
        }

        float followAngle = followRotVector.magnitude;
        Quaternion followRot = followAngle > 1e-5f ? Quaternion.AngleAxis(followAngle, followRotVector / followAngle) : Quaternion.identity;
        EyeInRig(followPos, followRot, eyePos, eyeRot, out Vector3 followedEyePos, out Quaternion followedEyeRot);

        Quaternion lockedRot = Quaternion.Inverse(followedEyeRot);
        Vector3 lockedPos = -(lockedRot * followedEyePos);
        Vector3 pos = Vector3.Lerp(basePos, lockedPos, sightWeight);
        Quaternion rot = Quaternion.Slerp(baseRot, lockedRot, sightWeight);

        EyeInRig(kickPos, kickRot, eyePos, eyeRot, out Vector3 kickedEyePos, out _);
        pos.z += SightIntrusionPush(-(pos + rot * kickedEyePos).z);

        aimRig.localPosition = pos;
        aimRig.localRotation = rot;
    }

    private float SightIntrusionPush(float intrusion)
    {
        if (intrusion <= 0f) return 0f;
        if (maxSightIntrusion <= 0f) return intrusion;
        return intrusion - maxSightIntrusion * (float)System.Math.Tanh(intrusion / maxSightIntrusion);
    }

    private void GetKick(out Vector3 position, out Quaternion rotation)
    {
        position = Vector3.zero;
        rotation = Quaternion.identity;
        if (!holderCached) return;

        Quaternion toRestFrame = Quaternion.Inverse(holderLocalRestRot);
        rotation = toRestFrame * holder.localRotation;
        position = toRestFrame * (holder.localPosition - holderLocalRestPos);
    }

    private void FollowKick(Vector3 kickPos, Quaternion kickRot, float dt)
    {
        kickRot.ToAngleAxis(out float angle, out Vector3 axis);
        if (angle > 180f) angle -= 360f;
        float axisLength = axis.sqrMagnitude;
        Vector3 kickRotVector = axisLength > 0.5f && axisLength < 2f ? axis * angle : Vector3.zero;

        Spring(ref followPos, ref followPosVelocity, kickPos * recoilFollow, dt);
        Spring(ref followRotVector, ref followRotVelocity, kickRotVector * recoilFollow, dt);
    }

    private void Spring(ref Vector3 value, ref Vector3 velocity, Vector3 target, float dt)
    {
        float stiffness = Mathf.Max(recoilFollowStiffness, 0f);
        float omega = Mathf.Sqrt(stiffness);
        Vector3 accel = stiffness * (target - value) - 2f * recoilFollowDampingRatio * omega * velocity;
        velocity += accel * dt;
        value += velocity * dt;
    }

    private void ResetFollow()
    {
        followPos = Vector3.zero;
        followPosVelocity = Vector3.zero;
        followRotVector = Vector3.zero;
        followRotVelocity = Vector3.zero;
    }

    private void EyeInRig(Vector3 kickPos, Quaternion kickRot, Vector3 eyePos, Quaternion eyeRot, out Vector3 position, out Quaternion rotation)
    {
        position = holderRestPos + holderRestRot * (kickPos + kickRot * eyePos);
        rotation = holderRestRot * (kickRot * eyeRot);
    }

    private bool TryGetSightEye(Weapon active, out Vector3 position, out Quaternion rotation)
    {
        position = default;
        rotation = Quaternion.identity;
        if (!holderCached || active == null) return false;

        if (active != modelsOwner)
        {
            modelsOwner = active;
            activeModels = active.GetComponent<WeaponAttachmentModels>();
            ResetFollow();
        }
        if (activeModels != null && activeModels.TryGetScopeEyePose(out position, out rotation)) return true;
        return active.TryGetIronSightEyePose(out position, out rotation);
    }
}
