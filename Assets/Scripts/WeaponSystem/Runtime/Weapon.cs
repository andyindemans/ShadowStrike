using System;
using System.Collections.Generic;
using UnityEngine;

public class Weapon : MonoBehaviour
{
    private const float MinMuzzleToTargetDistance = 0.05f;

    //Config #=====================#
    public WeaponData data;
    public AmmoType currentAmmo;
    public Transform muzzle;           // spawn point for projectiles / VFX origin; falls back to caller origin
    public LayerMask hitMask = ~0;     // used by hitscan firer
    public GameObject impactEffect;

    //State #======================#
    public int magCount;
    public List<AttachmentData> attachments = new List<AttachmentData>();

    //Events (animation + UI hooks) #==========#
    public event Action OnFired;
    public event Action<Vector3, Vector3> OnBulletPath;       // hitscan: (muzzle, where the round stopped)
    public event Action<Projectile> OnProjectileLaunched;     // one per pellet
    public event Action OnReloadStart;
    public event Action OnReloadRound;                // per-round reload: a round starts going in
    public event Action OnReloadEnding;               // per-round reload: last round is in, returning to the hold
    public event Action OnReloadFinish;
    public event Action OnEquip;
    public event Action OnHolster;
    public event Action OnAimIn;
    public event Action OnAimOut;
    public event Action OnInspect;
    public event Action<int, int> OnAmmoChanged;      // (mag, reserve)
    public event Action<AttachmentData> OnAttachmentChanged;

    //Runtime
    private WeaponStats effectiveStats;
    private IFirer firer;
    private float nextFireTime;
    private AmmoReserve reserve;
    private bool initialized;
    private bool reloadStopRequested;
    private Transform aimPoint;
    private Vector3 holdPosition;
    private Quaternion holdRotation = Quaternion.identity;

    public WeaponStats EffectiveStats => effectiveStats;
    public bool IsReloading { get; private set; }
    public bool IsAiming { get; private set; }
    public bool IsCustomizing { get; private set; }

    private void Awake()
    {
        aimPoint = transform.Find(WeaponAttachmentModels.ScopeAimPointName);
        holdPosition = transform.localPosition;
        holdRotation = transform.localRotation;
    }

    public void Initialize(AmmoReserve ammoReserve)
    {
        reserve = ammoReserve;
        if (data != null)
        {
            if (currentAmmo == null) currentAmmo = data.defaultAmmo;
            if (magCount == 0) magCount = data.magSize;
        }
        RebuildStats();
        initialized = true;
    }

    private void OnEnable()
    {
        if (!initialized) return;
        RebuildStats();
        OnEquip?.Invoke();
        RaiseAmmoChanged();
    }

    private void OnDisable()
    {
        if (!initialized) return;
        if (IsAiming)
        {
            IsAiming = false;
            OnAimOut?.Invoke();
        }
        IsCustomizing = false;
        if (IsReloading)
        {
            CancelInvoke();
            IsReloading = false;
        }
        OnHolster?.Invoke();
    }

    public void RebuildStats()
    {
        if (data == null) return;
        effectiveStats = WeaponStats.Resolve(data, attachments, currentAmmo);
        firer = CreateFirer();
    }

    private IFirer CreateFirer()
    {
        switch (data.firingMode)
        {
            case FiringMode.Projectile: return new ProjectileFirer(projectile => OnProjectileLaunched?.Invoke(projectile));
            case FiringMode.Hitscan:
            default: return new HitscanFirer(hitMask, impactEffect, (from, to) => OnBulletPath?.Invoke(from, to));
        }
    }

    public bool TryFire(Vector3 origin, Vector3 direction)
    {
        if (data == null || currentAmmo == null) return false;
        if (IsCustomizing) return false;
        if (IsReloading)
        {
            reloadStopRequested = true;
            return false;
        }
        if (Time.time < nextFireTime) return false;
        if (magCount <= 0) return false;

        Physics.SyncTransforms();   // animated hitboxes otherwise trail what is drawn by up to a physics step
        Vector3 aimDirection = direction.normalized;
        var ctx = new FireContext
        {
            origin = muzzle != null ? muzzle.position : origin,
            direction = muzzle != null ? DirectionFromMuzzleToAimedPoint(origin, aimDirection) : aimDirection,
            stats = effectiveStats,
            ammo = currentAmmo,
            owner = transform,
            aiming = IsAiming,
        };
        firer.Fire(ctx);

        magCount--;
        nextFireTime = Time.time + 1f / Mathf.Max(0.01f, effectiveStats.fireRate);
        OnFired?.Invoke();
        RaiseAmmoChanged();
        return true;
    }

    // Falls back to the aim direction when the aimed point is not ahead of the muzzle (muzzle inside a wall).
    private Vector3 DirectionFromMuzzleToAimedPoint(Vector3 aimOrigin, Vector3 aimDirection)
    {
        float range = effectiveStats.range;
        Vector3 target = Physics.Raycast(aimOrigin, aimDirection, out RaycastHit hit, range, hitMask & Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
            ? hit.point
            : aimOrigin + aimDirection * range;

        Vector3 toTarget = target - muzzle.position;
        return Vector3.Dot(toTarget, aimDirection) > MinMuzzleToTargetDistance ? toTarget.normalized : aimDirection;
    }

    public bool StartReload()
    {
        if (IsReloading || IsCustomizing) return false;
        if (data == null || currentAmmo == null) return false;
        if (magCount >= data.magSize) return false;
        if (reserve == null || reserve.GetCount(currentAmmo) <= 0) return false;

        IsReloading = true;
        reloadStopRequested = false;
        OnReloadStart?.Invoke();
        if (data.reloadMode == ReloadMode.PerRound) Invoke(nameof(BeginReloadRound), data.reloadStartDuration);
        else Invoke(nameof(FinishReload), data.reloadDuration);
        return true;
    }

    private void BeginReloadRound()
    {
        OnReloadRound?.Invoke();
        Invoke(nameof(CompleteReloadRound), data.reloadRoundDuration);
    }

    private void CompleteReloadRound()
    {
        magCount += reserve.TryConsume(currentAmmo, 1);
        RaiseAmmoChanged();

        bool canLoadMore = magCount < data.magSize && reserve.GetCount(currentAmmo) > 0;
        if (canLoadMore && !reloadStopRequested)
        {
            BeginReloadRound();
            return;
        }

        OnReloadEnding?.Invoke();
        Invoke(nameof(FinishPerRoundReload), data.reloadEndDuration);
    }

    private void FinishPerRoundReload()
    {
        IsReloading = false;
        OnReloadFinish?.Invoke();
    }

    private void FinishReload()
    {
        IsReloading = false;
        int missing = data.magSize - magCount;
        int taken = reserve.TryConsume(currentAmmo, missing);
        magCount += taken;
        OnReloadFinish?.Invoke();
        RaiseAmmoChanged();
    }

    public void StartAim()
    {
        if (IsAiming || IsCustomizing) return;
        IsAiming = true;
        OnAimIn?.Invoke();
    }

    public void StopAim()
    {
        if (!IsAiming) return;
        IsAiming = false;
        OnAimOut?.Invoke();
    }

    public bool TryGetIronSightEyePose(out Vector3 position, out Quaternion rotation)
    {
        return TryGetEyePose(aimPoint, effectiveStats.adsProfile.eyeRelief, out position, out rotation);
    }

    // Eye pose eyeRelief behind sightAimPoint, in this weapon's parent (WeaponHolder) space at the prefab
    // hold pose, so the reload tilt still moves the sight. +z of the rotation is the line of sight.
    public bool TryGetEyePose(Transform sightAimPoint, float eyeRelief, out Vector3 position, out Quaternion rotation)
    {
        position = default;
        rotation = Quaternion.identity;
        if (sightAimPoint == null) return false;

        Quaternion aimRotation = Quaternion.Inverse(transform.rotation) * sightAimPoint.rotation;
        Vector3 eyePosition = transform.InverseTransformPoint(sightAimPoint.position) - aimRotation * Vector3.forward * eyeRelief;

        rotation = holdRotation * aimRotation;
        position = holdPosition + holdRotation * eyePosition;
        return true;
    }

    public void TriggerInspect()
    {
        OnInspect?.Invoke();
    }

    public bool StartCustomize()
    {
        if (IsCustomizing || IsReloading) return false;
        StopAim();
        IsCustomizing = true;
        return true;
    }

    public void StopCustomize()
    {
        IsCustomizing = false;
    }

    //Attachments #================#
    public AttachmentData GetAttachment(AttachmentSlot slot)
    {
        for (int i = 0; i < attachments.Count; i++)
        {
            if (attachments[i] != null && attachments[i].slot == slot) return attachments[i];
        }
        return null;
    }

    public bool CanAccept(AttachmentData attachment)
    {
        if (attachment == null || data == null) return false;
        return (data.allowedAttachmentSlots & attachment.slot) == attachment.slot;
    }

    public void AddAttachment(AttachmentData attachment)
    {
        if (!CanAccept(attachment)) return;
        // Replace any attachment already in this slot
        for (int i = attachments.Count - 1; i >= 0; i--)
        {
            if (attachments[i] != null && attachments[i].slot == attachment.slot)
            {
                attachments.RemoveAt(i);
            }
        }
        attachments.Add(attachment);
        RebuildStats();
        OnAttachmentChanged?.Invoke(attachment);
    }

    public void RemoveAttachment(AttachmentData attachment)
    {
        if (attachments.Remove(attachment))
        {
            RebuildStats();
            OnAttachmentChanged?.Invoke(attachment);
        }
    }

    private void RaiseAmmoChanged()
    {
        int reserveCount = (reserve != null && currentAmmo != null) ? reserve.GetCount(currentAmmo) : 0;
        OnAmmoChanged?.Invoke(magCount, reserveCount);
    }
}
