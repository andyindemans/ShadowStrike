using UnityEngine;

// Thin animation/FX bridge between a Weapon and its visual rig.
// Kept separate so clips/Animator can be authored & swapped without touching firing logic.
public class WeaponViewModel : MonoBehaviour
{
    //Animator parameter conventions #=========#
    public const string ParamFire     = "Fire";
    public const string ParamReload   = "Reload";
    public const string ParamEquip    = "Equip";
    public const string ParamHolster  = "Holster";
    public const string ParamInspect  = "Inspect";
    public const string ParamAiming   = "Aiming";
    public const string ParamEmpty    = "Empty";
    public const string ParamFireRate = "FireRate";
    public const string ParamReloadSpeed = "ReloadSpeed";
    public const string ParamReloadRound = "ReloadRound";
    public const string ParamReloadEnd   = "ReloadEnd";
    public const string ParamPerRoundReload = "PerRoundReload";

    //Refs #=======================#
    public Weapon weapon;
    public Animator animator;

    //Optional VFX #===============#
    public ParticleSystem muzzleFlash;

    private bool CanAnimate => animator != null && animator.isActiveAndEnabled;

    private void Reset()
    {
        weapon = GetComponentInParent<Weapon>();
        animator = GetComponent<Animator>();
    }

    private void Awake()
    {
        if (weapon == null) weapon = GetComponentInParent<Weapon>();
        if (animator == null) animator = GetComponent<Animator>();
    }

    private void OnEnable()
    {
        if (weapon == null) return;

        weapon.OnFired         += HandleFired;
        weapon.OnReloadStart   += HandleReloadStart;
        weapon.OnReloadRound   += HandleReloadRound;
        weapon.OnReloadEnding  += HandleReloadEnding;
        weapon.OnReloadFinish  += HandleReloadFinish;
        weapon.OnEquip         += HandleEquip;
        weapon.OnHolster       += HandleHolster;
        weapon.OnAimIn         += HandleAimIn;
        weapon.OnAimOut        += HandleAimOut;
        weapon.OnInspect       += HandleInspect;
        weapon.OnAmmoChanged   += HandleAmmoChanged;

        //Apply per-weapon animator override if one is supplied
        if (animator != null && weapon.data != null)
        {
            if (weapon.data.animatorOverride != null)
            {
                animator.runtimeAnimatorController = weapon.data.animatorOverride;
            }
            animator.SetFloat(ParamFireRate, weapon.data.fireRate);
            animator.SetBool(ParamPerRoundReload, weapon.data.reloadMode == ReloadMode.PerRound);
            SetReloadSpeed(weapon.data.ReloadOpeningDuration);
            animator.SetBool(ParamEmpty, weapon.magCount <= 0);
        }
    }

    private void OnDisable()
    {
        if (weapon == null) return;
        weapon.OnFired        -= HandleFired;
        weapon.OnReloadStart  -= HandleReloadStart;
        weapon.OnReloadRound  -= HandleReloadRound;
        weapon.OnReloadEnding -= HandleReloadEnding;
        weapon.OnReloadFinish -= HandleReloadFinish;
        weapon.OnEquip        -= HandleEquip;
        weapon.OnHolster      -= HandleHolster;
        weapon.OnAimIn        -= HandleAimIn;
        weapon.OnAimOut       -= HandleAimOut;
        weapon.OnInspect      -= HandleInspect;
        weapon.OnAmmoChanged  -= HandleAmmoChanged;
    }

    private void HandleFired()
    {
        if (CanAnimate) animator.SetTrigger(ParamFire);
        if (muzzleFlash != null) muzzleFlash.Play();
    }
    private void HandleReloadStart()
    {
        if (!CanAnimate) return;
        SetReloadSpeed(weapon.data.ReloadOpeningDuration);
        animator.SetTrigger(ParamReload);
    }
    private void HandleReloadRound()
    {
        if (!CanAnimate) return;
        SetReloadSpeed(weapon.data.reloadRoundDuration);
        animator.SetTrigger(ParamReloadRound);
    }
    private void HandleReloadEnding()
    {
        if (!CanAnimate) return;
        SetReloadSpeed(weapon.data.reloadEndDuration);
        animator.SetTrigger(ParamReloadEnd);
    }
    private void SetReloadSpeed(float phaseDuration)
    {
        animator.SetFloat(ParamReloadSpeed, 1f / Mathf.Max(0.01f, phaseDuration));
    }
    private void HandleReloadFinish() { /* hook for later — finalize anim, swap magazine model, etc. */ }
    private void HandleEquip()        { if (CanAnimate) animator.SetTrigger(ParamEquip); }
    private void HandleHolster()      { if (CanAnimate) animator.SetTrigger(ParamHolster); }
    private void HandleAimIn()        { if (CanAnimate) animator.SetBool(ParamAiming, true); }
    private void HandleAimOut()       { if (CanAnimate) animator.SetBool(ParamAiming, false); }
    private void HandleInspect()      { if (CanAnimate) animator.SetTrigger(ParamInspect); }
    private void HandleAmmoChanged(int mag, int reserve)
    {
        if (CanAnimate) animator.SetBool(ParamEmpty, mag <= 0);
    }
}
