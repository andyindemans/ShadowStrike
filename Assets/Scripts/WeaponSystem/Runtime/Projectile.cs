using System;
using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class Projectile : MonoBehaviour
{
    private static readonly List<Collider> penetratedColliders = new List<Collider>();

    //Config #=====================#
    public float lifetime = 5f;
    public GameObject impactEffect;
    public int maxPenetrations = 3;

    //Runtime #====================#
    private Rigidbody rb;
    private Collider ownCollider;
    private float damage;
    private Transform owner;
    private bool launched;
    private Vector3 lastVelocity;
    private int penetrations;

    //Events #=====================#
    public event Action<Projectile, Vector3> OnStopped;     // final hit point; not raised when lifetime runs out

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        ownCollider = GetComponent<Collider>();
    }

    public void Launch(Vector3 velocity, float damage, float gravityMultiplier, Transform owner)
    {
        this.damage = damage;
        this.owner = owner;

        rb.useGravity = gravityMultiplier > 0f;
        rb.linearVelocity = velocity;
        lastVelocity = velocity;
        launched = true;

        Destroy(gameObject, lifetime);
    }

    private void FixedUpdate()
    {
        if (launched) lastVelocity = rb.linearVelocity;
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (!launched) return;
        if (owner != null && collision.collider.transform.IsChildOf(owner)) return;
        if (collision.collider.TryGetComponent<Projectile>(out _)) return; // ignore other in-flight projectiles (e.g. shotgun pellets spawning together)

        Vector3 point = collision.contactCount > 0 ? collision.GetContact(0).point : transform.position;
        Vector3 normal = collision.contactCount > 0 ? collision.GetContact(0).normal : -transform.forward;

        if (collision.collider.TryGetComponent<IDamageable>(out var dmg))
        {
            dmg.TakeDamage(damage, point, normal, owner);
        }
        if (impactEffect != null)
        {
            Instantiate(impactEffect, point, Quaternion.LookRotation(normal));
        }

        if (TryPenetrate(collision.collider)) return;
        OnStopped?.Invoke(this, point);
        Destroy(gameObject);
    }

    // Passes through penetrable surfaces: stops colliding with that object and carries on at the pre-impact velocity
    private bool TryPenetrate(Collider surface)
    {
        if (ownCollider == null || penetrations >= maxPenetrations) return false;
        if (!surface.TryGetComponent<IPenetrable>(out var penetrable)) return false;

        penetrations++;
        damage *= penetrable.PenetrationDamageMultiplier;

        surface.GetComponents(penetratedColliders);
        for (int i = 0; i < penetratedColliders.Count; i++)
        {
            Physics.IgnoreCollision(ownCollider, penetratedColliders[i]);
        }
        rb.linearVelocity = lastVelocity;
        return true;
    }
}
