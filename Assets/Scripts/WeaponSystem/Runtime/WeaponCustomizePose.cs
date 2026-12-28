using UnityEngine;

// Drives a CustomizeRig transform's local pose toward the active weapon's CustomizePoseProfile
// while the attachment menu is open, turning the weapon side-on so every slot is visible.
//
// CustomizeRig sits between SlideRig and MotionRig so this composes with WeaponSlidePose
// (which owns SlideRig) and WeaponMotion (which owns MotionRig) without fighting them
// — each transform has a single writer.
public class WeaponCustomizePose : MonoBehaviour
{
    //Refs #=======================#
    public PlayerInventory inventory;
    public Transform customizeRig;

    //Runtime #====================#
    private Vector3 restPos;
    private Quaternion restRot;
    private bool restCached;

    private void Awake()
    {
        if (inventory == null) inventory = GetComponentInParent<PlayerInventory>();
    }

    private void Start()
    {
        if (customizeRig != null)
        {
            restPos = customizeRig.localPosition;
            restRot = customizeRig.localRotation;
            restCached = true;
        }
    }

    private void Update()
    {
        if (customizeRig == null || !restCached) return;

        Weapon active = inventory != null ? inventory.Active : null;
        CustomizePoseProfile profile = active != null ? active.EffectiveStats.customizePoseProfile : default;

        bool shouldPose = active != null && active.IsCustomizing;

        Vector3 targetPos = restPos;
        Quaternion targetRot = restRot;

        if (shouldPose)
        {
            Quaternion tilt = Quaternion.Euler(profile.rotationOffset);
            Vector3 pivotCompensation = profile.tiltPivot - tilt * profile.tiltPivot;

            targetPos = restPos + restRot * (profile.positionOffset + pivotCompensation);
            targetRot = restRot * tilt;
        }

        if (profile.lerpSpeed > 0f)
        {
            float t = 1f - Mathf.Exp(-profile.lerpSpeed * Time.deltaTime);
            customizeRig.localPosition = Vector3.Lerp(customizeRig.localPosition, targetPos, t);
            customizeRig.localRotation = Quaternion.Slerp(customizeRig.localRotation, targetRot, t);
        }
        else
        {
            customizeRig.localPosition = targetPos;
            customizeRig.localRotation = targetRot;
        }
    }
}
