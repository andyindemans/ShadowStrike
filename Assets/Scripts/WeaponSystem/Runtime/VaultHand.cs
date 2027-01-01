using UnityEngine;

// Plants the left hand on the obstacle during a vault: it leaves the gun, lands flat on the ledge Parkour found, stays
// there in the world while the player passes over it, and returns to the gun. Low obstacles and a hand that is busy with
// a reload or a throw are vaulted without it. Owns VaultHandTarget, which FirstPersonArms blends the left wrist onto.
public class VaultHand : MonoBehaviour, ILeftHandDriver
{
    public const string HandTargetName = "VaultHandTarget";

    //Refs #=======================#
    public Parkour parkour;
    public PlayerInventory inventory;
    public TacticalThrower thrower;

    //Config #=====================#
    public HandPose palmPose;
    public float minObstacleHeight = 0.5f;           // m; lower ones are stepped over
    public Vector3 palmOffset = new Vector3(0f, -0.0165f, 0.06f);   // middle of the palm in wrist space
    public float handYaw = 18f;                      // degrees the fingers turn inward
    public Vector3 approachOffset = new Vector3(0.03f, 0.16f, -0.12f);   // from the ledge, in the vault's direction
    //Shares of the vault
    public float reachStart = 0f;
    public float plantTime = 0.2f;
    public float releaseTime = 0.57f;
    public float returnTime = 0.85f;

    //Runtime #====================#
    private Transform handTarget;
    private Vector3 plantedPosition;
    private Quaternion vaultRotation;
    private bool planting;

    public float LeftHandWeight { get; private set; }
    public Transform LeftHandTarget => handTarget;
    public HandPose LeftHandPose => palmPose;

    private void Awake()
    {
        if (parkour == null) parkour = GetComponent<Parkour>();
        if (inventory == null) inventory = GetComponent<PlayerInventory>();
        if (thrower == null) thrower = GetComponent<TacticalThrower>();
        handTarget = new GameObject(HandTargetName).transform;
    }

    private void OnEnable()
    {
        parkour.OnVaultStarted += HandleVaultStarted;
        parkour.OnVaultFinished += HandleVaultFinished;
    }

    private void OnDisable()
    {
        parkour.OnVaultStarted -= HandleVaultStarted;
        parkour.OnVaultFinished -= HandleVaultFinished;
        HandleVaultFinished();
    }

    private void OnDestroy()
    {
        if (handTarget != null) Destroy(handTarget.gameObject);
    }

    private void Update()
    {
        if (!planting) return;

        float t = parkour.VaultProgress;
        float reach = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(reachStart, plantTime, t));
        float back = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(releaseTime, returnTime, t));
        LeftHandWeight = reach * (1f - back);
        handTarget.position = plantedPosition + vaultRotation * approachOffset * Mathf.Max(1f - reach, back);
    }

    private void HandleVaultStarted()
    {
        Weapon weapon = inventory != null ? inventory.Active : null;
        bool handFree = (weapon == null || !weapon.IsReloading) && (thrower == null || !thrower.IsThrowing);
        planting = handFree && parkour.HasLedge && parkour.ObstacleHeight >= minObstacleHeight;
        if (!planting) return;

        vaultRotation = Quaternion.LookRotation(parkour.VaultForward, Vector3.up);
        handTarget.rotation = vaultRotation * Quaternion.Euler(0f, handYaw, 0f);
        plantedPosition = parkour.LedgePoint - handTarget.rotation * palmOffset;
    }

    private void HandleVaultFinished()
    {
        planting = false;
        LeftHandWeight = 0f;
    }
}
