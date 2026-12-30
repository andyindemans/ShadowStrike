using UnityEngine;

// Turns an enemy's kinematic hitboxes into a jointed ragdoll when it dies. The parts carry real segment masses;
// damping and the velocity caps below keep the body heavy instead of flailing.
public class EnemyRagdoll : MonoBehaviour
{
    public const string CorpseLayerName = "Corpse";

    //Config #=====================#
    public float linearDamping = 0.1f;
    public float angularDamping = 2.5f;
    public float maxAngularVelocity = 7f;            // rad/s
    public float maxDepenetrationVelocity = 2f;      // m/s
    public int solverIterations = 12;
    public int solverVelocityIterations = 4;

    //Runtime #====================#
    private EnemyBodyPart[] parts;

    public bool IsActive { get; private set; }

    private void Awake()
    {
        parts = GetComponentsInChildren<EnemyBodyPart>();
    }

    public void Activate(Vector3 velocity, Collider[] ignoredColliders)
    {
        if (IsActive) return;
        IsActive = true;

        int corpseLayer = LayerMask.NameToLayer(CorpseLayerName);
        for (int i = 0; i < parts.Length; i++) Release(parts[i], velocity, corpseLayer, ignoredColliders);
        for (int i = 0; i < parts.Length; i++) Connect(parts[i]);
    }

    public void Push(EnemyBodyPart part, Vector3 impulse, Vector3 point)
    {
        if (IsActive) part.Body.AddForceAtPosition(impulse, point, ForceMode.Impulse);
    }

    private void Release(EnemyBodyPart part, Vector3 velocity, int corpseLayer, Collider[] ignoredColliders)
    {
        if (corpseLayer >= 0) part.gameObject.layer = corpseLayer;
        for (int i = 0; i < ignoredColliders.Length; i++)
        {
            if (ignoredColliders[i] != null) Physics.IgnoreCollision(part.Collider, ignoredColliders[i]);
        }

        Rigidbody body = part.Body;
        body.linearDamping = linearDamping;
        body.angularDamping = angularDamping;
        body.maxAngularVelocity = maxAngularVelocity;
        body.maxDepenetrationVelocity = maxDepenetrationVelocity;
        body.solverIterations = solverIterations;
        body.solverVelocityIterations = solverVelocityIterations;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.isKinematic = false;
        body.linearVelocity = velocity;
    }

    private static void Connect(EnemyBodyPart part)
    {
        if (part.connectedTo == null) return;

        CharacterJoint joint = part.gameObject.AddComponent<CharacterJoint>();
        joint.anchor = Vector3.zero;
        joint.axis = part.twistAxis;
        joint.swingAxis = part.swingAxis;
        joint.lowTwistLimit = Limit(part.lowTwistLimit);
        joint.highTwistLimit = Limit(part.highTwistLimit);
        joint.swing1Limit = Limit(part.swing1Limit);
        joint.swing2Limit = Limit(part.swing2Limit);
        joint.enableProjection = true;
        joint.enablePreprocessing = false;
        joint.connectedBody = part.connectedTo;
    }

    private static SoftJointLimit Limit(float degrees)
    {
        return new SoftJointLimit { limit = degrees };
    }
}
