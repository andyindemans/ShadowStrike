using System;
using System.Collections.Generic;
using UnityEngine;

// Turns an enemy's kinematic hitboxes into a jointed ragdoll when it dies, and tears single limbs off before or after
// that. The parts carry real segment masses; damping and the velocity caps below keep the body heavy instead of flailing.
public class EnemyRagdoll : MonoBehaviour
{
    private struct PendingSever
    {
        public EnemyBodyPart part;
        public Vector3 direction;
        public Vector3 velocity;
    }

    public const string CorpseLayerName = "Corpse";

    //Refs #=======================#
    public GameObject tornJointPrefab;               // +y points along the ripped cables
    public Material sparkMaterial;
    public Material smokeMaterial;

    //Config #=====================#
    public float linearDamping = 0.1f;
    public float angularDamping = 2.5f;
    public float maxAngularVelocity = 7f;            // rad/s
    public float maxDepenetrationVelocity = 2f;      // m/s
    public int solverIterations = 12;
    public int solverVelocityIterations = 4;
    public float severSpeed = 4f;                    // m/s a torn limb gets along the shot
    public float severLift = 1.5f;                   // m/s upward
    public float severSpin = 6f;                     // rad/s
    public float maxLimbSpeed = 7f;                  // m/s a hit can give a loose limb

    //Runtime #====================#
    private readonly List<PendingSever> pending = new List<PendingSever>();
    private readonly List<GameObject> looseLimbs = new List<GameObject>();
    private EnemyBodyPart[] parts;
    private int corpseLayer;

    public bool IsActive { get; private set; }
    public Collider[] IgnoredColliders { get; set; } = Array.Empty<Collider>();

    //The joints are built here, in the rest pose, because their limits count from the pose they are created in
    private void Awake()
    {
        corpseLayer = LayerMask.NameToLayer(CorpseLayerName);
        parts = GetComponentsInChildren<EnemyBodyPart>();
        for (int i = 0; i < parts.Length; i++) Connect(parts[i]);

        EnemySeverFX.Prepare(sparkMaterial, smokeMaterial);
    }

    private void OnDestroy()
    {
        for (int i = 0; i < looseLimbs.Count; i++)
        {
            if (looseLimbs[i] != null) Destroy(looseLimbs[i]);
        }
    }

    //After the Animator, so a limb comes off in the pose that is about to be drawn
    private void LateUpdate()
    {
        if (pending.Count == 0) return;
        for (int i = 0; i < pending.Count; i++) Sever(pending[i]);
        pending.Clear();
    }

    public void Activate(Vector3 velocity)
    {
        if (IsActive) return;
        IsActive = true;

        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i].gameObject.activeInHierarchy) Release(parts[i], velocity);
        }
    }

    public void Push(EnemyBodyPart part, Vector3 impulse, Vector3 point)
    {
        if (part.Body.isKinematic) return;
        if (part.IsSevered) impulse = Vector3.ClampMagnitude(impulse, part.Body.mass * maxLimbSpeed);
        part.Body.AddForceAtPosition(impulse, point, ForceMode.Impulse);
    }

    //One break per limb per frame: a blast or a load of pellets takes a limb off instead of opening every joint in it
    public bool TrySever(EnemyBodyPart part, Vector3 direction, Vector3 velocity)
    {
        if (!part.severable || part.connectedTo == null) return false;

        for (int i = 0; i < pending.Count; i++)
        {
            Transform other = pending[i].part.transform;
            if (part.transform.IsChildOf(other) || other.IsChildOf(part.transform)) return false;
        }

        pending.Add(new PendingSever { part = part, direction = direction, velocity = velocity });
        return true;
    }

    //The Animator keeps driving a bone that leaves its hierarchy, so the loose limb is a copy and the original is hidden
    private void Sever(PendingSever sever)
    {
        EnemyBodyPart part = sever.part;
        if (part == null || !part.gameObject.activeInHierarchy) return;

        EnemyBodyPart[] sources = part.GetComponentsInChildren<EnemyBodyPart>();
        var positions = new Vector3[sources.Length];
        var rotations = new Quaternion[sources.Length];
        for (int i = 1; i < sources.Length; i++)
        {
            Transform source = sources[i].transform;
            positions[i] = source.localPosition;
            rotations[i] = source.localRotation;
            source.localPosition = sources[i].RestPosition;
            source.localRotation = sources[i].RestRotation;
        }

        Vector3 velocity = part.Body.isKinematic ? sever.velocity : Vector3.ClampMagnitude(part.Body.linearVelocity, maxLimbSpeed);
        Transform body = part.connectedTo.transform;
        Vector3 tornPoint = body.TransformPoint(part.tornPoint);
        Vector3 tornDirection = body.TransformDirection(part.tornDirection).normalized;

        EnemyBodyPart limb = Instantiate(part, part.transform.position, part.transform.rotation, transform.parent);
        part.gameObject.SetActive(false);
        looseLimbs.Add(limb.gameObject);

        Destroy(limb.GetComponent<CharacterJoint>());
        limb.connectedTo = null;

        EnemyBodyPart[] copies = limb.GetComponentsInChildren<EnemyBodyPart>();
        velocity += sever.direction * severSpeed + Vector3.up * severLift;
        for (int i = 0; i < copies.Length; i++)
        {
            if (i > 0) copies[i].transform.SetLocalPositionAndRotation(positions[i], rotations[i]);
            copies[i].IsSevered = true;
            Release(copies[i], velocity);
        }
        limb.Body.angularVelocity = UnityEngine.Random.onUnitSphere * severSpin;

        AddTornJoint(body, tornPoint, tornDirection);
        AddTornJoint(limb.transform, limb.transform.position, -tornDirection);
        EnemySeverFX.Play(tornPoint, (tornDirection + sever.direction).normalized);
    }

    private void AddTornJoint(Transform parent, Vector3 position, Vector3 direction)
    {
        if (tornJointPrefab == null) return;
        Quaternion rotation = Quaternion.AngleAxis(UnityEngine.Random.Range(0f, 360f), direction) * Quaternion.FromToRotation(Vector3.up, direction);
        Instantiate(tornJointPrefab, position, rotation, parent);
    }

    private void Release(EnemyBodyPart part, Vector3 velocity)
    {
        if (corpseLayer >= 0) part.gameObject.layer = corpseLayer;
        for (int i = 0; i < IgnoredColliders.Length; i++)
        {
            if (IgnoredColliders[i] != null) Physics.IgnoreCollision(part.Collider, IgnoredColliders[i]);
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
