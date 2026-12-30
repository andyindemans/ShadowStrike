using System;
using UnityEngine;
using UnityEngine.AI;

// A wave enemy: walks the NavMesh toward its target and, when its health runs out, hands its body to EnemyRagdoll.
// Damage arrives through the EnemyBodyPart hitboxes.
[RequireComponent(typeof(EnemyRagdoll))]
public class Enemy : MonoBehaviour
{
    //Refs #=======================#
    public EnemyRagdoll ragdoll;

    //Config #=====================#
    public float maxHealth = 100f;
    public float moveSpeed = 3.5f;
    public float acceleration = 12f;
    public float turnSpeed = 360f;                   // deg/s
    public float stoppingDistance = 1.6f;
    public float agentRadius = 0.35f;                // avoidance size; the walkable area comes from EnemyNavMesh
    public float agentHeight = 1.85f;
    public float repathInterval = 0.25f;
    public float targetSnapDistance = 4f;            // how far from the target a NavMesh point is looked for
    public float hitImpulsePerDamage = 1f;           // newton-seconds on the part that was hit
    public float maxHitImpulse = 50f;

    //Events #=====================#
    public event Action<Enemy> OnDied;

    //Runtime #====================#
    private NavMeshAgent agent;
    private Transform target;
    private Collider[] targetColliders = Array.Empty<Collider>();
    private float health;
    private float nextRepathTime;

    public bool IsDead { get; private set; }

    private void Awake()
    {
        if (ragdoll == null) ragdoll = GetComponent<EnemyRagdoll>();
        health = maxHealth;

        agent = gameObject.AddComponent<NavMeshAgent>();
        agent.speed = moveSpeed;
        agent.acceleration = acceleration;
        agent.angularSpeed = turnSpeed;
        agent.stoppingDistance = stoppingDistance;
        agent.radius = agentRadius;
        agent.height = agentHeight;
        agent.baseOffset = 0f;
    }

    public void Initialize(Transform target, Collider[] targetColliders)
    {
        this.target = target;
        this.targetColliders = targetColliders ?? Array.Empty<Collider>();
        nextRepathTime = Time.time + UnityEngine.Random.value * repathInterval;
    }

    private void Update()
    {
        if (IsDead || target == null || Time.time < nextRepathTime) return;
        nextRepathTime = Time.time + repathInterval;

        if (!agent.isOnNavMesh) return;
        if (NavMesh.SamplePosition(target.position, out NavMeshHit hit, targetSnapDistance, NavMesh.AllAreas))
        {
            agent.SetDestination(hit.position);
        }
    }

    public void TakeHit(EnemyBodyPart part, float amount, Vector3 hitPoint, Vector3 hitNormal, Transform source)
    {
        if (amount <= 0f) return;

        float impulse = Mathf.Min(amount * hitImpulsePerDamage, maxHitImpulse);
        Vector3 push = HitDirection(hitPoint, hitNormal, source) * impulse;

        if (IsDead)
        {
            ragdoll.Push(part, push, hitPoint);
            return;
        }

        health = part.instantKill ? 0f : health - amount * part.damageMultiplier;
        if (health <= 0f) Die(part, push, hitPoint);
    }

    private void Die(EnemyBodyPart part, Vector3 push, Vector3 hitPoint)
    {
        IsDead = true;

        Vector3 velocity = agent.velocity;
        agent.enabled = false;
        Destroy(agent);

        ragdoll.Activate(velocity, targetColliders);
        ragdoll.Push(part, push, hitPoint);
        OnDied?.Invoke(this);
    }

    private static Vector3 HitDirection(Vector3 hitPoint, Vector3 hitNormal, Transform source)
    {
        Vector3 fallback = -hitNormal;
        if (source == null) return fallback;

        Vector3 direction = hitPoint - source.position;
        if (direction.sqrMagnitude < 1e-4f) return fallback;
        direction.Normalize();
        return Vector3.Dot(direction, fallback) > 0.1f ? direction : fallback;
    }
}
