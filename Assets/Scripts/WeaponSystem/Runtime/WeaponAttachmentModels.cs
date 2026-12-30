using System.Collections.Generic;
using UnityEngine;

// Mounts the model of every equipped attachment on the weapon's AttachPoint_<Slot> child,
// and optionally hides the gun model's iron sights while a scope is equipped.
public class WeaponAttachmentModels : MonoBehaviour
{
    private static readonly AttachmentSlot[] Slots =
    {
        AttachmentSlot.Muzzle, AttachmentSlot.Barrel, AttachmentSlot.Rails, AttachmentSlot.Scope, AttachmentSlot.Grip, AttachmentSlot.Stock,
    };

    //Refs #=======================#
    public Weapon weapon;
    public List<GameObject> ironSights = new List<GameObject>();

    //Config #=====================#
    public bool hideSightsWithScope;

    //Runtime #====================#
    private readonly AttachmentData[] mounted = new AttachmentData[Slots.Length];
    private readonly GameObject[] models = new GameObject[Slots.Length];

    private void Awake()
    {
        if (weapon == null) weapon = GetComponentInParent<Weapon>();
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
