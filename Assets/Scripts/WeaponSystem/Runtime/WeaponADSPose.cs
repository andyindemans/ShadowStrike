using UnityEngine;

// Drives an AimRig transform's local pose toward the active weapon's ADSProfile when aiming,
// or, when a mounted scope model has an AimPoint, so the camera looks through that scope.
//
// AimRig sits between PlayerCam and WeaponHolder so this composes with WeaponRecoil
// (which owns weaponHolder's local pose) and WeaponMotion (which owns MotionRig's
// local pose) without fighting them — each transform has a single writer.
public class WeaponADSPose : MonoBehaviour
{
    //Refs #=======================#
    public PlayerInventory inventory;
    public Transform aimRig;

    //Runtime #====================#
    private Vector3 restPos;
    private Quaternion restRot;
    private bool restCached;
    private Vector3 holderRestPos;
    private Quaternion holderRestRot;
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
            restCached = true;
        }

        Transform holder = inventory != null ? inventory.weaponHolder : null;
        if (aimRig != null && holder != null)
        {
            holderRestPos = aimRig.InverseTransformPoint(holder.position);
            holderRestRot = Quaternion.Inverse(aimRig.rotation) * holder.rotation;
            holderCached = true;
        }
    }

    private void Update()
    {
        if (aimRig == null || !restCached) return;

        Weapon active = inventory != null ? inventory.Active : null;
        ADSProfile profile = active != null ? active.EffectiveStats.adsProfile : default;
        bool aiming = active != null && active.IsAiming;

        Vector3 targetPos = restPos;
        Quaternion targetRot = restRot;
        if (aiming && TryGetScopeEyeInRig(active, out Vector3 eyePos, out Quaternion eyeRot))
        {
            targetRot = Quaternion.Inverse(eyeRot);
            targetPos = -(targetRot * eyePos);
        }
        else if (aiming)
        {
            targetPos = restPos + profile.aimPositionOffset;
            targetRot = restRot * Quaternion.Euler(profile.aimRotationOffset);
        }

        if (profile.adsLerpSpeed > 0f)
        {
            float t = 1f - Mathf.Exp(-profile.adsLerpSpeed * Time.deltaTime);
            aimRig.localPosition = Vector3.Lerp(aimRig.localPosition, targetPos, t);
            aimRig.localRotation = Quaternion.Slerp(aimRig.localRotation, targetRot, t);
        }
        else
        {
            aimRig.localPosition = targetPos;
            aimRig.localRotation = targetRot;
        }
    }

    private bool TryGetScopeEyeInRig(Weapon active, out Vector3 position, out Quaternion rotation)
    {
        position = default;
        rotation = Quaternion.identity;
        if (!holderCached) return false;

        if (active != modelsOwner)
        {
            modelsOwner = active;
            activeModels = active.GetComponent<WeaponAttachmentModels>();
        }
        if (activeModels == null || !activeModels.TryGetScopeEyePose(out Vector3 eyePos, out Quaternion eyeRot)) return false;

        position = holderRestPos + holderRestRot * eyePos;
        rotation = holderRestRot * eyeRot;
        return true;
    }
}
