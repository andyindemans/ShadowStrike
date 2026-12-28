using UnityEngine;

// Drives a SlideRig transform's local pose toward the active weapon's SlidePoseProfile
// while the player is sliding, canting the viewmodel so the arms clear the body.
//
// SlideRig sits between SprintRig and MotionRig so this composes with WeaponSprintPose
// (which owns SprintRig) and WeaponMotion (which owns MotionRig) without fighting them
// — each transform has a single writer.
public class WeaponSlidePose : MonoBehaviour
{
    //Refs #=======================#
    public PlayerInventory inventory;
    public Movement movement;
    public Transform slideRig;

    //Runtime #====================#
    private Vector3 restPos;
    private Quaternion restRot;
    private bool restCached;

    private void Awake()
    {
        if (inventory == null) inventory = GetComponentInParent<PlayerInventory>();
        if (movement == null)  movement  = GetComponentInParent<Movement>();
    }

    private void Start()
    {
        if (slideRig != null)
        {
            restPos = slideRig.localPosition;
            restRot = slideRig.localRotation;
            restCached = true;
        }
    }

    private void Update()
    {
        if (slideRig == null || !restCached) return;

        Weapon active = inventory != null ? inventory.Active : null;
        SlidePoseProfile profile = active != null ? active.EffectiveStats.slidePoseProfile : default;

        bool sliding = movement != null && movement.isSliding && movement.crouching;
        bool aiming = active != null && active.IsAiming;
        bool shouldPose = active != null && sliding && !aiming && !active.IsCustomizing;

        Vector3 targetPos = restPos;
        Quaternion targetRot = restRot;

        if (shouldPose)
        {
            Quaternion tilt = Quaternion.Euler(profile.slideRotationOffset);
            Vector3 pivotCompensation = profile.tiltPivot - tilt * profile.tiltPivot;

            targetPos = restPos + restRot * (profile.slidePositionOffset + pivotCompensation);
            targetRot = restRot * tilt;
        }

        if (profile.lerpSpeed > 0f)
        {
            float t = 1f - Mathf.Exp(-profile.lerpSpeed * Time.deltaTime);
            slideRig.localPosition = Vector3.Lerp(slideRig.localPosition, targetPos, t);
            slideRig.localRotation = Quaternion.Slerp(slideRig.localRotation, targetRot, t);
        }
        else
        {
            slideRig.localPosition = targetPos;
            slideRig.localRotation = targetRot;
        }
    }
}
