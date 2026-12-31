using System;
using UnityEngine;

[Flags]
public enum EnemyLimbs
{
    None = 0,
    LeftArm = 1,
    RightArm = 2,
    LeftLeg = 4,
    RightLeg = 8,
    Arms = LeftArm | RightArm,
    Legs = LeftLeg | RightLeg,
}

// One rigid part of an enemy: a hitbox while the enemy is alive, a ragdoll body once it is dead or the part is torn off.
// The joint fields describe how EnemyRagdoll hangs this part from connectedTo.
[RequireComponent(typeof(Rigidbody), typeof(BoxCollider))]
public class EnemyBodyPart : MonoBehaviour, IDamageable
{
    //Refs #=======================#
    public Enemy enemy;
    public Rigidbody connectedTo;                    // the part this one hangs from; none on the pelvis

    //Config #=====================#
    public float damageMultiplier = 1f;
    public bool instantKill;
    public EnemyLimbs limb;                          // the limb this part belongs to; none on the torso and head
    public bool severable;
    public Vector3 tornPoint;                        // connectedTo's space: where the ripped joint shows on the body
    public Vector3 tornDirection = Vector3.up;       // connectedTo's space: where its cables point
    public Vector3 twistAxis = Vector3.right;        // this part's space
    public Vector3 swingAxis = Vector3.forward;
    public float lowTwistLimit = -20f;               // degrees; positive twist swings the part forward
    public float highTwistLimit = 20f;
    public float swing1Limit = 10f;
    public float swing2Limit;

    //Runtime #====================#
    public Rigidbody Body { get; private set; }
    public Collider Collider { get; private set; }
    public Vector3 RestPosition { get; private set; }       // local
    public Quaternion RestRotation { get; private set; }
    public bool IsSevered { get; set; }

    private void Awake()
    {
        if (enemy == null) enemy = GetComponentInParent<Enemy>();
        Body = GetComponent<Rigidbody>();
        Collider = GetComponent<Collider>();
        RestPosition = transform.localPosition;
        RestRotation = transform.localRotation;
    }

    public void TakeDamage(float amount, Vector3 hitPoint, Vector3 hitNormal, Transform source)
    {
        if (enemy != null) enemy.TakeHit(this, amount, hitPoint, hitNormal, source);
    }
}
