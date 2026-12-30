using System.Collections.Generic;
using UnityEngine;

// Mounts the model of every equipped attachment on the weapon's AttachPoint_<Slot> child,
// optionally hides the gun model's iron sights while a scope is equipped, and reports
// where the eye goes to look through the mounted scope.
public class WeaponAttachmentModels : MonoBehaviour
{
    public const string ScopeAimPointName = "AimPoint";

    private static readonly AttachmentSlot[] Slots =
    {
        AttachmentSlot.Muzzle, AttachmentSlot.Barrel, AttachmentSlot.Rails, AttachmentSlot.Scope, AttachmentSlot.Grip, AttachmentSlot.Stock,
    };
    private static readonly int ScopeIndex = System.Array.IndexOf(Slots, AttachmentSlot.Scope);

    //Refs #=======================#
    public Weapon weapon;
    public List<GameObject> ironSights = new List<GameObject>();

    //Config #=====================#
    public bool hideSightsWithScope;

    //Runtime #====================#
    private readonly AttachmentData[] mounted = new AttachmentData[Slots.Length];
    private readonly GameObject[] models = new GameObject[Slots.Length];
    private Transform scopeAimPoint;
    private Vector3 holdPosition;
    private Quaternion holdRotation = Quaternion.identity;

    private void Awake()
    {
        if (weapon == null) weapon = GetComponentInParent<Weapon>();
        if (weapon == null) return;
        holdPosition = weapon.transform.localPosition;
        holdRotation = weapon.transform.localRotation;
    }

    // Eye pose for aiming through the mounted scope, in the weapon root's parent (WeaponHolder) space
    // at the prefab hold pose. +z of the rotation is the scope's line of sight.
    public bool TryGetScopeEyePose(out Vector3 position, out Quaternion rotation)
    {
        position = default;
        rotation = Quaternion.identity;
        if (scopeAimPoint == null || mounted[ScopeIndex] is not ScopeAttachment scope) return false;

        Transform root = weapon.transform;
        Quaternion aimRotation = Quaternion.Inverse(root.rotation) * scopeAimPoint.rotation;
        Vector3 eyePosition = root.InverseTransformPoint(scopeAimPoint.position) - aimRotation * Vector3.forward * scope.eyeRelief;

        rotation = holdRotation * aimRotation;
        position = holdPosition + holdRotation * eyePosition;
        return true;
    }

    private void OnEnable()
    {
        if (weapon == null) return;
        weapon.OnAttachmentChanged += HandleAttachmentChanged;
        SyncModels();
    }

    private void OnDisable()
    {
        if (weapon == null) return;
        weapon.OnAttachmentChanged -= HandleAttachmentChanged;
    }

    private void HandleAttachmentChanged(AttachmentData changed)
    {
        SyncModels();
    }

    private void SyncModels()
    {
        for (int i = 0; i < Slots.Length; i++)
        {
            AttachmentData equipped = weapon.GetAttachment(Slots[i]);
            if (equipped == mounted[i]) continue;

            if (models[i] != null) Destroy(models[i]);
            models[i] = null;
            mounted[i] = equipped;
            if (equipped == null || equipped.modelPrefab == null) continue;

            Transform anchor = weapon.transform.Find(WeaponAttachmentMenu.AnchorPrefix + Slots[i]);
            if (anchor != null) models[i] = Instantiate(equipped.modelPrefab, anchor, false);
        }

        GameObject scopeModel = models[ScopeIndex];
        scopeAimPoint = scopeModel != null ? scopeModel.transform.Find(ScopeAimPointName) : null;
        SyncIronSights();
    }

    private void SyncIronSights()
    {
        bool hidden = hideSightsWithScope && weapon.GetAttachment(AttachmentSlot.Scope) != null;
        for (int i = 0; i < ironSights.Count; i++)
        {
            if (ironSights[i] != null) ironSights[i].SetActive(!hidden);
        }
    }
}
