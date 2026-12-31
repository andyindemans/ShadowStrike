using UnityEngine;

// Shows a weapon's shots: plays the muzzle flash and hands every round to TracerFX. Both start at the exit of the
// mounted muzzle device (its MuzzleTip child), else at the weapon's muzzle.
public class WeaponMuzzleFX : MonoBehaviour
{
    public const string MuzzleTipName = "MuzzleTip";

    //Refs #=======================#
    public Weapon weapon;
    public WeaponAttachmentModels attachmentModels;

    //Config #=====================#
    public MuzzleFlash flashPrefab;         // replaced by MuzzleAttachment.muzzleFlashPrefab while one is mounted
    public float flashScale = 1f;
    public float aimFlashScale = 0.6f;      // × flashScale while aiming
    public Material tracerMaterial;

    //Runtime #====================#
    private MuzzleFlash flash;
    private MuzzleFlash flashSource;

    private Transform Exit
    {
        get
        {
            if (attachmentModels != null && attachmentModels.MuzzleTip != null) return attachmentModels.MuzzleTip;
            return weapon.muzzle != null ? weapon.muzzle : transform;
        }
    }

    private void Awake()
    {
        if (weapon == null) weapon = GetComponentInParent<Weapon>();
        if (attachmentModels == null) attachmentModels = GetComponent<WeaponAttachmentModels>();
        TracerFX.Prepare(tracerMaterial);
    }

    private void OnEnable()
    {
        if (weapon == null) return;
        weapon.OnFired += HandleFired;
        weapon.OnBulletPath += HandleBulletPath;
        weapon.OnProjectileLaunched += HandleProjectileLaunched;
        weapon.OnAttachmentChanged += HandleAttachmentChanged;
        SyncFlash();
    }

    private void OnDisable()
    {
        if (weapon == null) return;
        weapon.OnFired -= HandleFired;
        weapon.OnBulletPath -= HandleBulletPath;
        weapon.OnProjectileLaunched -= HandleProjectileLaunched;
        weapon.OnAttachmentChanged -= HandleAttachmentChanged;
    }

    private void HandleFired()
    {
        if (flash == null) return;
        Transform exit = Exit;
        flash.transform.SetPositionAndRotation(exit.position, exit.rotation);
        flash.Play(weapon.IsAiming ? flashScale * aimFlashScale : flashScale);
    }

    private void HandleBulletPath(Vector3 from, Vector3 to)
    {
        TracerFX.Fire(Exit, to, weapon.currentAmmo.tracer);
    }

    private void HandleProjectileLaunched(Projectile projectile)
    {
        TracerFX.Follow(Exit, projectile, weapon.currentAmmo.tracer);
    }

    private void HandleAttachmentChanged(AttachmentData changed)
    {
        SyncFlash();
    }

    private void SyncFlash()
    {
        var device = weapon.GetAttachment(AttachmentSlot.Muzzle) as MuzzleAttachment;
        MuzzleFlash source = device != null && device.muzzleFlashPrefab != null ? device.muzzleFlashPrefab : flashPrefab;
        if (source == flashSource) return;

        if (flash != null) Destroy(flash.gameObject);
        flash = source != null ? Instantiate(source, transform, false) : null;
        flashSource = source;
    }
}
