using System.Collections.Generic;
using UnityEngine;

// Thrown charge: held in the hand, launched by TacticalThrower, sticks pad-first to the first surface it hits
// and explodes when detonated. Blastables are breached, other damageables take falloff damage, loose bodies are pushed.
[RequireComponent(typeof(Rigidbody))]
public class StickyBomb : MonoBehaviour
{
    private static readonly Collider[] overlap = new Collider[2048];
    private static readonly HashSet<Component> touched = new HashSet<Component>();

    //Refs #=======================#
    public Renderer armedLight;
    public Material fireMaterial;
    public Material smokeMaterial;

    //Config #=====================#
    public float blastRadius = 4f;
    public float blastDamage = 200f;
    public float breachRadius = 0.9f;
    public float breachDamage = 250f;
    public float blastForce = 8f;                    // m/s velocity change at the centre
    public float blastUpwards = 0.5f;
    public float padOffset = 0.025f;                 // m from the centre to the sticky pad
    public float blinkRate = 2f;                     // Hz while armed

    //Runtime #====================#
    private Rigidbody rb;
    private RigidbodyInterpolation flightInterpolation;
    private Collider[] colliders;
    private Collider[] ignoredColliders = System.Array.Empty<Collider>();
    private Transform owner;
    private bool armed;
    private bool stuck;
    private bool detonated;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        flightInterpolation = rb.interpolation;
        colliders = GetComponentsInChildren<Collider>();
    }

    private void Update()
    {
        if (armedLight != null) armedLight.enabled = !armed || Mathf.Repeat(Time.time * blinkRate, 1f) < 0.5f;
    }

    //In the hand it rides the hand target, so it must not lag behind on interpolation
    public void Hold()
    {
        rb.isKinematic = true;
        rb.interpolation = RigidbodyInterpolation.None;
        for (int i = 0; i < colliders.Length; i++) colliders[i].enabled = false;
    }

    public void Launch(Vector3 velocity, Transform owner, Collider[] ignore)
    {
        this.owner = owner;
        ignoredColliders = ignore ?? System.Array.Empty<Collider>();

        for (int i = 0; i < colliders.Length; i++)
        {
            colliders[i].enabled = true;
            for (int k = 0; k < ignoredColliders.Length; k++)
            {
                if (ignoredColliders[k] != null) Physics.IgnoreCollision(colliders[i], ignoredColliders[k]);
            }
        }

        rb.isKinematic = false;
        rb.interpolation = flightInterpolation;
        rb.linearVelocity = velocity;
        armed = true;
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (!armed || stuck || collision.contactCount == 0) return;

        ContactPoint contact = collision.GetContact(0);
        Stick(contact.point, contact.normal, collision.rigidbody);
    }

    private void Stick(Vector3 point, Vector3 normal, Rigidbody surfaceBody)
    {
        stuck = true;
        bool attachToBody = surfaceBody != null && !surfaceBody.isKinematic;

        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        if (!attachToBody) rb.isKinematic = true;

        Quaternion rotation = Quaternion.FromToRotation(transform.up, normal) * transform.rotation;
        transform.SetPositionAndRotation(point + normal * padOffset, rotation);

        if (attachToBody) gameObject.AddComponent<FixedJoint>().connectedBody = surfaceBody;
    }

    public void Detonate()
    {
        if (detonated) return;
        detonated = true;

        Vector3 center = transform.position;
        ApplyBlast(center);
        PushBodies(center);
        ExplosionFX.For(fireMaterial, smokeMaterial).Play(center, transform.up);
        Destroy(gameObject);
    }

    private void ApplyBlast(Vector3 center)
    {
        touched.Clear();
        int count = Physics.OverlapSphereNonAlloc(center, blastRadius, overlap, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider hit = overlap[i];
            if (IsOwnCollider(hit)) continue;

            if (hit.TryGetComponent<IBlastable>(out var blastable))
            {
                if (touched.Add((Component)blastable)) blastable.TakeBlast(center, breachRadius, breachDamage, owner);
                continue;
            }

            if (!hit.TryGetComponent<IDamageable>(out var damageable) || !touched.Add((Component)damageable)) continue;

            Vector3 closest = ClosestPoint(hit, center);
            float distance = Vector3.Distance(center, closest);
            Vector3 normal = distance > 1e-4f ? (center - closest) / distance : transform.up;
            damageable.TakeDamage(blastDamage * (1f - Mathf.Clamp01(distance / blastRadius)), closest, normal, owner);
        }
    }

    private void PushBodies(Vector3 center)
    {
        touched.Clear();
        int count = Physics.OverlapSphereNonAlloc(center, blastRadius, overlap, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Rigidbody body = overlap[i].attachedRigidbody;
            if (body == null || body == rb || body.isKinematic || IsPlayerBody(body) || !touched.Add(body)) continue;
            body.AddExplosionForce(blastForce, center, blastRadius, blastUpwards, ForceMode.VelocityChange);
        }
    }

    private bool IsOwnCollider(Collider hit)
    {
        for (int i = 0; i < colliders.Length; i++)
        {
            if (colliders[i] == hit) return true;
        }
        return false;
    }

    private bool IsPlayerBody(Rigidbody body)
    {
        for (int i = 0; i < ignoredColliders.Length; i++)
        {
            if (ignoredColliders[i] != null && ignoredColliders[i].attachedRigidbody == body) return true;
        }
        return false;
    }

    private static Vector3 ClosestPoint(Collider hit, Vector3 point)
    {
        if (hit is MeshCollider mesh && !mesh.convex) return hit.bounds.ClosestPoint(point);
        return hit.ClosestPoint(point);
    }
}
