using UnityEngine;

// Drives an AimRig transform's local pose toward the active weapon's ADSProfile when aiming,
// or, when a mounted scope model has an AimPoint, so the camera looks through that scope.
// The scope lock is re-solved every frame against WeaponHolder's live recoil pose, so the
// eye stays on the AimPoint through the kick; only the blend into the lock is smoothed.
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

    //Runtime #====================#
    private Vector3 restPos;
    private Quaternion restRot;
    private bool restCached;
    private Vector3 basePos;
    private Quaternion baseRot;
    private float scopeWeight;
    private Transform holder;
    private Vector3 holderRestPos;          // WeaponHolder in AimRig space, all rigs at rest
    private Quaternion holderRestRot;
    private Vector3 holderLocalRestPos;     // WeaponHolder's own local pose without recoil
    private Quaternion holderLocalRestRot;
    private bool holderCached;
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
        bool scoped = TryGetScopeEyeInRig(active, out Vector3 eyePos, out Quaternion eyeRot);

        float t = profile.adsLerpSpeed > 0f ? 1f - Mathf.Exp(-profile.adsLerpSpeed * Time.deltaTime) : 1f;
        basePos = Vector3.Lerp(basePos, targetPos, t);
        baseRot = Quaternion.Slerp(baseRot, targetRot, t);
        scopeWeight = Mathf.Lerp(scopeWeight, aiming && scoped ? 1f : 0f, t);

        if (!scoped)
        {
            aimRig.localPosition = basePos;
            aimRig.localRotation = baseRot;
            return;
        }

        Quaternion lockedRot = Quaternion.Inverse(eyeRot);
        Vector3 lockedPos = -(lockedRot * eyePos);
        aimRig.localPosition = Vector3.Lerp(basePos, lockedPos, scopeWeight);
        aimRig.localRotation = Quaternion.Slerp(baseRot, lockedRot, scopeWeight);
    }

    private bool TryGetScopeEyeInRig(Weapon active, out Vector3 position, out Quaternion rotation)
    {
        position = default;
        rotation = Quaternion.identity;
        if (!holderCached || active == null) return false;

        if (active != modelsOwner)
        {
            modelsOwner = active;
            activeModels = active.GetComponent<WeaponAttachmentModels>();
        }
        if (activeModels == null || !activeModels.TryGetScopeEyePose(out Vector3 eyePos, out Quaternion eyeRot)) return false;

        Quaternion toRestFrame = Quaternion.Inverse(holderLocalRestRot);
        Quaternion recoilRot = toRestFrame * holder.localRotation;
        Vector3 recoilPos = toRestFrame * (holder.localPosition - holderLocalRestPos);

        position = holderRestPos + holderRestRot * (recoilPos + recoilRot * eyePos);
        rotation = holderRestRot * (recoilRot * eyeRot);
        return true;
    }
}
