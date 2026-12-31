using System;
using UnityEngine;
using UnityEngine.AI;

// A wave enemy: walks the NavMesh toward its target, slows when it is hit, crawls once it has lost a leg and, when its
// health runs out, hands its body to EnemyRagdoll. Damage arrives through the EnemyBodyPart hitboxes; EnemyAnimation
// reacts to the events.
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
    public float dismemberDamage = 45f;              // damage of one hit, before multipliers, that tears a limb off

    //Crawling, after losing a leg #=#
    public float crawlSpeed = 1f;
    public float crawlSpeedPerLostArm = 0.5f;        // multiplier
    public float crawlTurnSpeed = 120f;
    public float crawlStoppingDistance = 2f;         // the arms reach further forward than a standing robot
    public float crawlHeight = 0.6f;
    public float fallDuration = 0.8f;                // s on the way down, standing still; matches the Fall clip

    //Slow-down after a hit: speed multiplier and seconds #=#
    public float flinchSpeed = 0.7f;
    public float flinchDuration = 0.25f;
    public float buckleSpeed = 0.45f;                // leg hits
    public float buckleDuration = 0.4f;
    public float staggerSpeed = 0.2f;                // an arm torn off
    public float staggerDuration = 0.7f;

    //Events #=====================#
    public event Action<Enemy> OnDied;
    public event Action<EnemyBodyPart, Vector3, Vector3, float> OnHit;   // (part, world point, world direction, damage); survived
    public event Action<EnemyLimbs> OnLimbLost;                          // survived
    public event Action OnCrawlStarted;

    //Runtime #====================#
    private NavMeshAgent agent;
    private Transform target;
    private float health;
    private float nextRepathTime;
    private float slowMultiplier = 1f;
    private float slowEndTime;
    private float fallEndTime;

    public bool IsDead { get; private set; }
    public bool IsCrawling { get; private set; }
    public EnemyLimbs LostLimbs { get; private set; }
    public Vector3 Velocity => IsDead ? Vector3.zero : agent.velocity;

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
        ragdoll.IgnoredColliders = targetColliders ?? Array.Empty<Collider>();
        nextRepathTime = Time.time + UnityEngine.Random.value * repathInterval;
    }

    private void Update()
    {
        if (IsDead) return;

        agent.speed = CurrentSpeed();
        if (target == null || Time.time < nextRepathTime) return;
        nextRepathTime = Time.time + repathInterval;

        if (!agent.isOnNavMesh) return;
        if (NavMesh.SamplePosition(target.position, out NavMeshHit hit, targetSnapDistance, NavMesh.AllAreas))
        {
            agent.SetDestination(hit.position);
        }
    }

    private float CurrentSpeed()
    {
        if (!IsCrawling) return Time.time < slowEndTime ? moveSpeed * slowMultiplier : moveSpeed;
        if (Time.time < fallEndTime) return 0f;

        float speed = crawlSpeed;
        if ((LostLimbs & EnemyLimbs.LeftArm) != 0) speed *= crawlSpeedPerLostArm;
        if ((LostLimbs & EnemyLimbs.RightArm) != 0) speed *= crawlSpeedPerLostArm;
        return Time.time < slowEndTime ? speed * slowMultiplier : speed;
    }

    public void TakeHit(EnemyBodyPart part, float amount, Vector3 hitPoint, Vector3 hitNormal, Transform source)
    {
        if (amount <= 0f) return;

        Vector3 direction = HitDirection(hitPoint, hitNormal, source);
        Vector3 push = direction * Mathf.Min(amount * hitImpulsePerDamage, maxHitImpulse);
        bool severs = amount >= dismemberDamage && ragdoll.TrySever(part, direction, Velocity);
        EnemyBodyPart pushed = severs ? part.connectedTo.GetComponent<EnemyBodyPart>() : part;

        if (IsDead || part.IsSevered)
        {
            ragdoll.Push(pushed, push, hitPoint);
            return;
        }

        health = part.instantKill ? 0f : health - amount * part.damageMultiplier;
        if (health <= 0f)
        {
            Die(pushed, push, hitPoint);
            return;
        }

        if (severs) LoseLimb(part.limb);
        else React(part, amount, hitPoint, direction);
    }

    private void React(EnemyBodyPart part, float amount, Vector3 hitPoint, Vector3 direction)
    {
        bool buckles = !IsCrawling && (part.limb & EnemyLimbs.Legs) != 0;
        if (buckles) SlowDown(buckleSpeed, buckleDuration);
        else SlowDown(flinchSpeed, flinchDuration);

        OnHit?.Invoke(part, hitPoint, direction, amount);
    }

    private void LoseLimb(EnemyLimbs limb)
    {
        LostLimbs |= limb;
        if (!IsCrawling && (limb & EnemyLimbs.Legs) != 0)
        {
            StartCrawling();
            return;
        }

        SlowDown(staggerSpeed, staggerDuration);
        OnLimbLost?.Invoke(limb);
    }

    private void StartCrawling()
    {
        IsCrawling = true;
        fallEndTime = Time.time + fallDuration;
        agent.angularSpeed = crawlTurnSpeed;
        agent.stoppingDistance = crawlStoppingDistance;
        agent.height = crawlHeight;
        OnCrawlStarted?.Invoke();
    }

    private void SlowDown(float multiplier, float duration)
    {
        //A light hit does not cut a heavier reaction short
        if (Time.time < slowEndTime && slowMultiplier < multiplier) return;
        slowMultiplier = multiplier;
        slowEndTime = Time.time + duration;
    }

    private void Die(EnemyBodyPart part, Vector3 push, Vector3 hitPoint)
    {
        Vector3 velocity = agent.velocity;
        IsDead = true;
        agent.enabled = false;
        Destroy(agent);

        ragdoll.Activate(velocity);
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
