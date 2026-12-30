using UnityEngine;

public class HitscanFirer : IFirer
{
    private const int MaxPenetrations = 4;
    private const float PenetrationStep = 0.002f;   // re-cast from just inside the penetrated surface

    private readonly LayerMask hitMask;
    private readonly GameObject impactEffect;

    public HitscanFirer(LayerMask hitMask, GameObject impactEffect)
    {
        this.hitMask = hitMask;
        this.impactEffect = impactEffect;
    }

    public void Fire(in FireContext ctx)
    {
        float spread = ctx.aiming ? ctx.stats.adsSpread : ctx.stats.hipSpread;
        Vector3 dir = Spread.Apply(ctx.direction, spread);
        Vector3 origin = ctx.origin;
        float range = ctx.stats.range;
        float damage = ctx.stats.damage;

        for (int i = 0; i <= MaxPenetrations; i++)
        {
            if (!Physics.Raycast(origin, dir, out RaycastHit hit, range, hitMask, QueryTriggerInteraction.Ignore))
            {
                Debug.DrawRay(origin, dir * range, Color.yellow, 0.1f);
                return;
            }

            if (hit.collider.TryGetComponent<IDamageable>(out var dmg))
            {
                dmg.TakeDamage(damage, hit.point, hit.normal, ctx.owner);
            }
            if (impactEffect != null)
            {
                Object.Instantiate(impactEffect, hit.point, Quaternion.LookRotation(hit.normal));
            }
            Debug.DrawLine(origin, hit.point, Color.red, 0.1f);

            if (!hit.collider.TryGetComponent<IPenetrable>(out var penetrable)) return;
            damage *= penetrable.PenetrationDamageMultiplier;
            range -= hit.distance + PenetrationStep;
            origin = hit.point + dir * PenetrationStep;
        }
    }
}
