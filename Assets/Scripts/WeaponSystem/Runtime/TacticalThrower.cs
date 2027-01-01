using System;
using UnityEngine;

// Uses the inventory's tactical slot: with no charge out it throws one underhand with the left arm while the gun
// stays in the right hand; with a charge out it detonates it. Owns ThrowHandTarget (created under the view camera),
// which FirstPersonArms blends the left wrist onto by LeftHandWeight.
public class TacticalThrower : MonoBehaviour, ILeftHandDriver
{
    public const string HandTargetName = "ThrowHandTarget";
    private const float GroundSearchDistance = 20f;

    [Serializable]
    public struct HandKey
    {
        public float time;              // s from the start of the throw
        public Vector3 position;        // camera space
        public Vector3 knuckles;        // camera-space direction of the wrist's +z
        public Vector3 backOfHand;      // camera-space direction of the wrist's +y
    }

    //Refs #=======================#
    public PlayerInventory inventory;
    public Movement movement;
    public Camera viewCamera;

    //Config #=====================#
    public LayerMask aimMask = Physics.DefaultRaycastLayers;
    public float grabTime = 0.3f;                    // the hand closes on the charge at the hip
    public float releaseTime = 0.6f;
    public float duration = 0.95f;
    public float blendInTime = 0.12f;
    public float blendOutStart = 0.78f;
    public Vector3 heldOffset = new Vector3(0f, -0.042f, 0.07f);   // charge centre in wrist space, palm side
    public Vector3 heldEuler = Vector3.zero;
    public float flightTimeBase = 0.25f;             // s
    public float flightTimePerMeter = 0.06f;         // s/m
    public HandPose holdPose;                        // fingers around the charge
    public HandPose openPose;                        // before the grab and after the release
    public HandKey[] keys = DefaultKeys();

    //Events #=====================#
    public event Action OnThrowStarted;
    public event Action OnThrowFinished;

    //Runtime #====================#
    private Transform handTarget;
    private Collider[] playerColliders;
    private TacticalData throwing;
    private StickyBomb held;
    private StickyBomb armed;
    private float throwClock = -1f;

    public bool IsThrowing => throwClock >= 0f;
    public bool HasChargeOut => armed != null;
    public float LeftHandWeight { get; private set; }
    public Transform LeftHandTarget => handTarget;
    public HandPose LeftHandPose => held != null ? holdPose : openPose;

    private void Awake()
    {
        if (inventory == null) inventory = GetComponent<PlayerInventory>();
        if (movement == null) movement = GetComponentInParent<Movement>();
        if (viewCamera == null && movement != null) viewCamera = movement.camera;
        playerColliders = movement != null ? movement.GetComponents<Collider>() : Array.Empty<Collider>();

        if (viewCamera != null)
        {
            handTarget = new GameObject(HandTargetName).transform;
            handTarget.SetParent(viewCamera.transform, false);
            PoseHand(0f);
        }
    }

    //Build the explosion effects at load, not in the frame of the first detonation
    private void Start()
    {
        TacticalData data = inventory != null ? inventory.ActiveTactical : null;
        if (data != null && data.prefab != null) ExplosionFX.For(data.prefab.fireMaterial, data.prefab.smokeMaterial);
    }

    private void OnDisable()
    {
        if (held != null)
        {
            Destroy(held.gameObject);
            held = null;
            if (inventory != null) inventory.RefundTactical();
        }
        if (IsThrowing) Finish();
    }

    private void Update()
    {
        if (!IsThrowing) return;

        float previous = throwClock;
        throwClock += Time.deltaTime;
        PoseHand(throwClock);
        LeftHandWeight = Weight(throwClock);

        if (previous < grabTime && throwClock >= grabTime) Grab();
        if (previous < releaseTime && throwClock >= releaseTime) Release();
        if (throwClock >= duration) Finish();
    }

    public void Use()
    {
        if (IsThrowing) return;
        if (armed != null)
        {
            Detonate();
            return;
        }
        TryThrow();
    }

    private void TryThrow()
    {
        if (handTarget == null || inventory == null) return;

        TacticalData data = inventory.ActiveTactical;
        if (data == null || data.prefab == null) return;

        Weapon weapon = inventory.Active;
        if (weapon != null && (weapon.IsReloading || weapon.IsCustomizing)) return;
        if (!inventory.TryConsumeTactical()) return;

        throwing = data;
        throwClock = 0f;
        OnThrowStarted?.Invoke();
    }

    private void Grab()
    {
        held = Instantiate(throwing.prefab, handTarget);
        held.transform.localPosition = heldOffset;
        held.transform.localRotation = Quaternion.Euler(heldEuler);
        held.Hold();
    }

    private void Release()
    {
        if (held == null) return;

        Vector3 start = held.transform.position;
        Vector3 target = AimPoint(throwing.throwRange);
        float flightTime = flightTimeBase + flightTimePerMeter * Vector3.Distance(start, target);
        Vector3 velocity = (target - start) / flightTime - 0.5f * flightTime * Physics.gravity;

        held.transform.SetParent(null, true);
        held.Launch(velocity, transform, playerColliders);
        armed = held;
        held = null;
    }

    private void Finish()
    {
        throwClock = -1f;
        LeftHandWeight = 0f;
        OnThrowFinished?.Invoke();
    }

    private void Detonate()
    {
        StickyBomb bomb = armed;
        armed = null;
        bomb.Detonate();
    }

    // The surface under the crosshair within range, else the ground below the point at full range
    private Vector3 AimPoint(float range)
    {
        Transform eye = viewCamera.transform;
        if (Physics.Raycast(eye.position, eye.forward, out RaycastHit hit, range, aimMask, QueryTriggerInteraction.Ignore))
        {
            return hit.point;
        }

        Vector3 far = eye.position + eye.forward * range;
        if (Physics.Raycast(far, Vector3.down, out hit, GroundSearchDistance, aimMask, QueryTriggerInteraction.Ignore))
        {
            return hit.point;
        }
        return far;
    }

    private float Weight(float t)
    {
        if (t < blendInTime) return Mathf.SmoothStep(0f, 1f, t / blendInTime);
        if (t > blendOutStart) return 1f - Mathf.SmoothStep(0f, 1f, (t - blendOutStart) / Mathf.Max(duration - blendOutStart, 1e-4f));
        return 1f;
    }

    private void PoseHand(float t)
    {
        if (handTarget == null || keys == null || keys.Length == 0) return;

        int last = keys.Length - 1;
        int i = 0;
        while (i < last && t >= keys[i + 1].time) i++;
        if (i >= last)
        {
            handTarget.SetLocalPositionAndRotation(keys[last].position, KeyRotation(keys[last]));
            return;
        }

        HandKey a = keys[i];
        HandKey b = keys[i + 1];
        float u = Mathf.Clamp01((t - a.time) / Mathf.Max(b.time - a.time, 1e-4f));
        Vector3 before = keys[Mathf.Max(i - 1, 0)].position;
        Vector3 after = keys[Mathf.Min(i + 2, last)].position;

        handTarget.SetLocalPositionAndRotation(
            CatmullRom(before, a.position, b.position, after, u),
            Quaternion.Slerp(KeyRotation(a), KeyRotation(b), u));
    }

    private static Quaternion KeyRotation(in HandKey key)
    {
        return Quaternion.LookRotation(key.knuckles, key.backOfHand);
    }

    private static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float u)
    {
        float u2 = u * u;
        float u3 = u2 * u;
        return 0.5f * (2f * p1 + (p2 - p0) * u + (2f * p0 - 5f * p1 + 4f * p2 - p3) * u2 + (3f * p1 - p0 - 3f * p2 + p3) * u3);
    }

    // Grip -> drop -> hip pouch (grab) -> wind back with the palm forward -> underhand swing, palm up (release)
    // -> follow through -> back toward the grip
    private static HandKey[] DefaultKeys()
    {
        return new[]
        {
            Key(0.00f, new Vector3(-0.14f, -0.27f, 0.36f), new Vector3(0.5f, 0.16f, 0.86f), new Vector3(-0.5f, 0.6f, 0f)),
            Key(0.14f, new Vector3(-0.22f, -0.50f, 0.20f), new Vector3(0.6f, -0.35f, 0.7f), new Vector3(-1f, 0f, 0f)),
            Key(0.30f, new Vector3(-0.20f, -0.72f, 0.03f), new Vector3(0.42f, -0.89f, 0.19f), new Vector3(-1f, 0f, 0f)),
            Key(0.46f, new Vector3(-0.23f, -0.68f, -0.10f), new Vector3(0.5f, -0.85f, -0.2f), new Vector3(0f, 0.35f, -1f)),
            Key(0.60f, new Vector3(-0.16f, -0.42f, 0.42f), new Vector3(0.25f, 0.08f, 0.97f), new Vector3(0f, -1f, 0.2f)),
            Key(0.72f, new Vector3(-0.14f, -0.30f, 0.48f), new Vector3(0.14f, 0.33f, 0.93f), new Vector3(0f, -1f, 0.5f)),
            Key(0.95f, new Vector3(-0.14f, -0.28f, 0.38f), new Vector3(0.45f, 0.15f, 0.88f), new Vector3(-0.5f, 0.6f, 0f)),
        };
    }

    private static HandKey Key(float time, Vector3 position, Vector3 knuckles, Vector3 backOfHand)
    {
        return new HandKey { time = time, position = position, knuckles = knuckles, backOfHand = backOfHand };
    }
}
