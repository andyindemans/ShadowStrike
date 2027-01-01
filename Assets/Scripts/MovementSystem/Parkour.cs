using System;
using UnityEngine;

public class Parkour : MonoBehaviour
{
    //Assignables #===============================#
    public float vaultDuration = 0.55f;
    public float vaultForwardReach = 1.5f;
    public float vaultClearance = 0.3f;
    public float vaultMinExitSpeed = 4f;
    public float vaultRise = 0.38f;             // m the player's centre passes over the obstacle's top
    public float vaultCameraDip = 9f;           // degrees at the middle of the vault
    public float vaultCameraRoll = 5f;          // toward the planted left hand
    public float ledgeReach = 0.3f;             // m to the left of the player the hand looks for the ledge
    public LayerMask whatIsVaultable;

    //Privates
    private Rigidbody rb;
    private Movement movementParams;
    private float playerHeight;
    private float characterHeight;
    private Transform orientation;
    private Vector3 vaultTargetPos;
    private Vector3 vaultStartPos;
    private float vaultPassY;
    private float vaultClock;
    private float lastObstacleTopY;
    private float preVaultSpeed;

    //Bools
    public bool isVaulting = false;

    //Vault state, read by the body, the left hand and the gun pose
    public event Action OnVaultStarted;
    public event Action OnVaultFinished;
    public bool HasLedge { get; private set; }
    public Vector3 LedgePoint { get; private set; }         // on top of the obstacle, to the player's left
    public Vector3 VaultForward { get; private set; }
    public float ObstacleHeight { get; private set; }       // m above the player's feet

    //Follows the interpolated Rigidbody, which is drawn one physics step late
    public float VaultProgress => isVaulting
        ? Mathf.Clamp01((vaultClock - Time.fixedDeltaTime + Time.time - Time.fixedTime) / vaultDuration)
        : 0f;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
    }

    // Start is called before the first frame update
    void Start()
    {
        movementParams = GetComponent<Movement>();
        orientation = movementParams.orientation;
        playerHeight = GetComponent<Renderer>().bounds.size.y * 2.5f;
        characterHeight = GetComponent<Renderer>().bounds.size.y;
    }

    // Update is called once per frame
    void Update()
    {
        if (!isVaulting) return;

        float swing = Mathf.Sin(VaultProgress * Mathf.PI);
        movementParams.vaultPitchOffset = vaultCameraDip * swing;
        movementParams.vaultRollOffset = vaultCameraRoll * swing;
    }

    //Used for RigidBodies
    void FixedUpdate()
    {
        if (isVaulting) TickVault();
    }


    //Parkour moves #=============================#
    public bool TryStartVault()
    {
        orientation = movementParams.orientation;
        if (!IsObstacleVaultable()) return false;

        StartVault();
        return true;
    }

    private void StartVault()
    {
        Vector3 forwardFlat = new Vector3(orientation.forward.x, 0f, orientation.forward.z).normalized;
        vaultStartPos = transform.position;
        vaultTargetPos = ComputeVaultTarget(forwardFlat);
        vaultPassY = Mathf.Max(lastObstacleTopY + vaultRise, Mathf.Min(vaultStartPos.y, vaultTargetPos.y));
        vaultClock = 0f;
        VaultForward = forwardFlat;
        HasLedge = TryFindLedge(forwardFlat, out Vector3 ledge);
        LedgePoint = ledge;

        preVaultSpeed = rb.linearVelocity.magnitude;
        rb.linearVelocity = Vector3.zero;
        rb.isKinematic = true;

        movementParams.StartCrouch(default);
        isVaulting = true;
        OnVaultStarted?.Invoke();
    }

    // Casts straight down from the forward-reach X/Z above the obstacle top
    // to find the actual landing surface — whether that's the top of a thick
    // obstacle or the ground on the far side of a thin one.
    private Vector3 ComputeVaultTarget(Vector3 forwardFlat)
    {
        Vector3 target = transform.position + forwardFlat * vaultForwardReach;
        Vector3 scanOrigin = new Vector3(target.x, lastObstacleTopY + 2f, target.z);

        float surfaceY = lastObstacleTopY;
        if (Physics.Raycast(scanOrigin, Vector3.down, out RaycastHit hit, 20f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            surfaceY = hit.point.y;

        target.y = surfaceY + characterHeight * 0.5f + vaultClearance;
        return target;
    }

    // Top of the obstacle just behind its near edge, where the left hand can be planted. The edge is looked for on the
    // hand's own side, because it runs away from the player when the obstacle is approached at an angle.
    private bool TryFindLedge(Vector3 forwardFlat, out Vector3 ledge)
    {
        ledge = Vector3.zero;
        Vector3 left = Vector3.Cross(forwardFlat, Vector3.up);
        for (int i = 0; i < 4; i++)
        {
            float side = i < 2 ? ledgeReach : ledgeReach * 0.5f;
            float inset = i % 2 == 0 ? 0.1f : 0.04f;
            Vector3 origin = transform.position + left * side;
            origin.y = lastObstacleTopY - 0.05f;
            if (!Physics.Raycast(origin, forwardFlat, out RaycastHit edge, vaultForwardReach, whatIsVaultable, QueryTriggerInteraction.Ignore)) continue;

            origin = edge.point + forwardFlat * inset;
            origin.y = lastObstacleTopY + 0.3f;
            if (!Physics.Raycast(origin, Vector3.down, out RaycastHit top, 0.4f, whatIsVaultable, QueryTriggerInteraction.Ignore)) continue;

            ledge = top.point;
            return true;
        }
        return false;
    }

    private void TickVault()
    {
        vaultClock += Time.fixedDeltaTime;
        if (vaultClock >= vaultDuration)
        {
            rb.position = vaultTargetPos;
            EndVault();
            return;
        }
        rb.MovePosition(VaultPosition(vaultClock / vaultDuration));
    }

    // Up first, then forward: over the obstacle at vaultPassY halfway, arriving at about the exit speed
    private Vector3 VaultPosition(float t)
    {
        Vector3 position = Vector3.Lerp(vaultStartPos, vaultTargetPos, 0.4f * t + 0.6f * t * t);
        position.y = t < 0.5f
            ? Mathf.SmoothStep(vaultStartPos.y, vaultPassY, t / 0.45f)
            : Mathf.SmoothStep(vaultPassY, vaultTargetPos.y, (t - 0.5f) / 0.5f);
        return position;
    }

    private void EndVault()
    {
        rb.isKinematic = false;
        Vector3 exitForward = new Vector3(orientation.forward.x, 0f, orientation.forward.z).normalized;
        rb.linearVelocity = exitForward * Mathf.Max(preVaultSpeed, vaultMinExitSpeed);
        movementParams.StopCrouch(default);
        movementParams.vaultPitchOffset = 0f;
        movementParams.vaultRollOffset = 0f;
        isVaulting = false;
        OnVaultFinished?.Invoke();
    }

    private bool IsObstacleVaultable()
    {
        float feetY = transform.position.y - characterHeight * 0.5f;
        float maxObstacleY = feetY + characterHeight * 0.65f;

        // Forward ray at ~15% height (knee/shin) to detect any obstacle directly in front
        Vector3 rayOrigin = new Vector3(transform.position.x, feetY + characterHeight * 0.15f, transform.position.z);
        const float reach = 1.0f;

        Debug.DrawRay(rayOrigin, orientation.forward * reach, Color.yellow);

        if (!Physics.Raycast(rayOrigin, orientation.forward, out RaycastHit hit, reach, whatIsVaultable, QueryTriggerInteraction.Ignore))
            return false;

        // Read the obstacle's AABB top to decide if it's low enough to vault
        float obstacleTopY = hit.collider.bounds.max.y;
        float obstacleHeight = obstacleTopY - feetY;
        if (obstacleHeight <= 0.1f || obstacleTopY > maxObstacleY) return false;

        lastObstacleTopY = obstacleTopY;
        ObstacleHeight = obstacleHeight;
        return true;
    }
}
