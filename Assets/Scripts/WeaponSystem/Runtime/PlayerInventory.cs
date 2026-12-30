using System;
using System.Collections.Generic;
using UnityEngine;

public class PlayerInventory : MonoBehaviour
{
    public const int SLOT_COUNT = 2;

    //Refs #=======================#
    public Transform weaponHolder;

    //Loadout #====================#
    public Weapon[] startingLoadout = new Weapon[SLOT_COUNT];   // weapon prefabs, spawned under weaponHolder
    public int activeSlot = 0;

    //Ammo #=======================#
    public AmmoReserve reserve;

    //Tactical (third slot) #======#
    public List<TacticalData> tacticals = new List<TacticalData>();
    public int activeTactical = 0;

    //Runtime #====================#
    private readonly Weapon[] slots = new Weapon[SLOT_COUNT];
    private int[] tacticalCounts;

    //Events #=====================#
    public event Action<Weapon, Weapon> OnWeaponChanged; // (oldActive, newActive)

    public Weapon Active => GetSlot(activeSlot);

    public TacticalData ActiveTactical =>
        activeTactical >= 0 && activeTactical < tacticals.Count ? tacticals[activeTactical] : null;

    public int TacticalCount =>
        tacticalCounts != null && ActiveTactical != null ? tacticalCounts[activeTactical] : 0;

    public Weapon GetSlot(int slot)
    {
        return (slot >= 0 && slot < slots.Length) ? slots[slot] : null;
    }

    private void Awake()
    {
        if (reserve == null) reserve = GetComponent<AmmoReserve>();
        if (weaponHolder == null)
        {
            var recoil = GetComponentInParent<WeaponRecoil>();
            if (recoil != null) weaponHolder = recoil.weaponHolder;
        }
        if (weaponHolder == null) Debug.LogError("PlayerInventory has no weaponHolder to spawn weapons under.", this);
        activeSlot = Mathf.Clamp(activeSlot, 0, slots.Length - 1);
    }

    private void Start()
    {
        if (startingLoadout != null)
        {
            for (int i = 0; i < Mathf.Min(startingLoadout.Length, SLOT_COUNT); i++)
            {
                if (startingLoadout[i] != null) slots[i] = Spawn(startingLoadout[i]);
            }
        }
        //Now enable the active slot — this fires OnEnable → OnEquip / OnAmmoChanged cleanly.
        if (Active != null) Active.gameObject.SetActive(true);

        tacticalCounts = new int[tacticals.Count];
        for (int i = 0; i < tacticals.Count; i++)
        {
            tacticalCounts[i] = tacticals[i] != null ? tacticals[i].maxCarried : 0;
        }
    }

    public bool TryConsumeTactical()
    {
        if (TacticalCount <= 0) return false;
        tacticalCounts[activeTactical]--;
        return true;
    }

    public void RefundTactical()
    {
        if (ActiveTactical == null || tacticalCounts == null) return;
        tacticalCounts[activeTactical] = Mathf.Min(tacticalCounts[activeTactical] + 1, ActiveTactical.maxCarried);
    }

    public void Equip(int slot)
    {
        if (slot < 0 || slot >= slots.Length) return;
        if (slots[slot] == null) return;
        if (slot == activeSlot && slots[slot].gameObject.activeSelf) return;

        var oldActive = Active;
        if (oldActive != null) oldActive.gameObject.SetActive(false);

        activeSlot = slot;
        var newActive = Active;
        if (newActive != null) newActive.gameObject.SetActive(true);

        OnWeaponChanged?.Invoke(oldActive, newActive);
    }

    public void Cycle(int direction)
    {
        if (direction == 0 || slots == null || slots.Length == 0) return;
        int step = direction > 0 ? 1 : -1;
        for (int i = 1; i <= slots.Length; i++)
        {
            int idx = ((activeSlot + step * i) % slots.Length + slots.Length) % slots.Length;
            if (slots[idx] != null) { Equip(idx); return; }
        }
    }

    public bool PickUp(Weapon weaponPrefab, int preferredSlot = -1)
    {
        if (weaponPrefab == null) return false;
        int target = preferredSlot >= 0 && preferredSlot < slots.Length ? preferredSlot : FindEmptySlot();
        if (target < 0) target = activeSlot; // replace active if full

        var replaced = slots[target];
        if (replaced != null)
        {
            replaced.gameObject.SetActive(false);
            Destroy(replaced.gameObject);
        }

        var spawned = Spawn(weaponPrefab);
        slots[target] = spawned;

        if (target == activeSlot)
        {
            spawned.gameObject.SetActive(true);
            OnWeaponChanged?.Invoke(replaced, spawned);
        }
        return true;
    }

    private Weapon Spawn(Weapon weaponPrefab)
    {
        var weapon = Instantiate(weaponPrefab, weaponHolder, false);
        //Disable before Initialize so no OnEnable event fires on a half-set-up weapon.
        weapon.gameObject.SetActive(false);
        weapon.Initialize(reserve);
        return weapon;
    }

    private int FindEmptySlot()
    {
        for (int i = 0; i < slots.Length; i++) if (slots[i] == null) return i;
        return -1;
    }
}
