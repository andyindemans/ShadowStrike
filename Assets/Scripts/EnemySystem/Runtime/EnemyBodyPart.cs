using UnityEngine;

// One rigid part of an enemy: a hitbox while the enemy is alive, a ragdoll body once it is dead.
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
    public Vector3 twistAxis = Vector3.right;        // this part's space
    public Vector3 swingAxis = Vector3.forward;
    public float lowTwistLimit = -20f;               // degrees; positive twist swings the part forward
    public float highTwistLimit = 20f;
    public float swing1Limit = 10f;
    public float swing2Limit;

    //Runtime #====================#
    public Rigidbody Body { get; private set; }
    public Collider Collider { get; private set; }

    private void Awake()
    {
        if (enemy == null) enemy = GetComponentInParent<Enemy>();
        Body = GetComponent<Rigidbody>();
        Collider = GetComponent<Collider>();
    }

    public void TakeDamage(float amount, Vector3 hitPoint, Vector3 hitNormal, Transform source)
    {
        if (enemy != null) enemy.TakeHit(this, amount, hitPoint, hitNormal, source);
    }
}
