using UnityEngine;

// The first-person body: torso and legs under the view camera, without arms (those belong to the weapon).
// Stands the model on the floor below the player, turns it with the look yaw and picks its clips from Movement and
// Parkour. It writes only its own root; the Animator writes the bones. Runs after MoveCamera has placed the view.
[DefaultExecutionOrder(10)]
public class PlayerBody : MonoBehaviour
{
    //Animator conventions #=========#
    public const string ParamVelocityX = "VelocityX";    // m/s to the right
    public const string ParamVelocityZ = "VelocityZ";    // m/s forward
    public const string ParamCrouch = "Crouch";          // 0 standing .. 1 crouched
    public const string ParamRate = "Rate";              // playback speed of the moving clips
    public const string ParamLookDown = "LookDown";      // 0 level .. 1 looking fully down
    public const string ParamVault = "Vault";            // 0..1 through the vault
    public const string StateGround = "Ground";
    public const string StateJump = "Jump";
    public const string StateFall = "Fall";
    public const string StateSlide = "Slide";
    public const string StateWallrunL = "Wallrun_L";
    public const string StateWallrunR = "Wallrun_R";
    public const string StateVault = "Vault";
    public const string StateLand = "Land";
    private const int BaseLayer = 0;
    private const int LandLayer = 1;                     // additive

    private static readonly int VelocityX = Animator.StringToHash(ParamVelocityX);
    private static readonly int VelocityZ = Animator.StringToHash(ParamVelocityZ);
    private static readonly int Crouch = Animator.StringToHash(ParamCrouch);
    private static readonly int Rate = Animator.StringToHash(ParamRate);
    private static readonly int LookDown = Animator.StringToHash(ParamLookDown);
    private static readonly int Vault = Animator.StringToHash(ParamVault);
    private static readonly int Ground = Animator.StringToHash(StateGround);
    private static readonly int Jump = Animator.StringToHash(StateJump);
    private static readonly int Fall = Animator.StringToHash(StateFall);
    private static readonly int Slide = Animator.StringToHash(StateSlide);
    private static readonly int WallrunL = Animator.StringToHash(StateWallrunL);
    private static readonly int WallrunR = Animator.StringToHash(StateWallrunR);
    private static readonly int VaultState = Animator.StringToHash(StateVault);
    private static readonly int Land = Animator.StringToHash(StateLand);

    //Refs #=======================#
    public Movement movement;
    public Parkour parkour;
    public Animator animator;

    //Config #=====================#
    public float standingEyeHeight = 1.65f;              // m over the soles, as the clips were authored
    public float crouchedEyeHeight = 0.825f;
    public float runClipSpeed = 6f;                      // m/s of the fastest clips
    public float crouchClipSpeed = 3f;
    public float wallrunClipSpeed = 7f;
    public float velocitySmoothing = 14f;                // 1/s
    public float heightSmoothing = 30f;
    public LayerMask groundMask = 201;                   // Default, Ground, Wall, Vault
    public float floorReach = 0.12f;                     // m below the soles that still counts as standing
    public float jumpSpeed = 1.5f;                       // m/s upwards that counts as having left the floor
    public float stateBlend = 0.14f;                     // s
    public float vaultBlend = 0.08f;
    public float minLandSpeed = 2f;                      // m/s of fall that starts to show in the knees
    public float fullLandSpeed = 12f;
    public float lookDownStart = 15f;                    // degrees of pitch
    public float lookDownFull = 65f;

    //Runtime #====================#
    private Rigidbody body;
    private Transform view;
    private Vector3 velocity;                            // smoothed, in the body's space
    private float soleHeight;                            // world height of the root
    private float viewHeight;
    private float fallSpeed;
    private int state;
    private bool onFloor = true;

    private void Awake()
    {
        if (movement == null) movement = GetComponentInParent<Movement>();
        if (movement == null) movement = FindAnyObjectByType<Movement>();
        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (movement == null) return;

        if (parkour == null) parkour = movement.GetComponent<Parkour>();
        body = movement.GetComponent<Rigidbody>();
        view = movement.camera.transform;
        state = Ground;
    }

    private void Start()
    {
        if (movement == null) return;
        viewHeight = view.position.y;
        soleHeight = viewHeight - standingEyeHeight;
    }

    private void LateUpdate()
    {
        if (movement == null) return;

        bool wasOnFloor = onFloor;
        onFloor = TryGetFloor(out float floorHeight);

        //In the air the body hangs from the view and the smoothing must not lag behind a fall
        Vector3 position = view.position;
        if (!onFloor) soleHeight += position.y - viewHeight;
        viewHeight = position.y;
        float target = onFloor ? floorHeight : viewHeight - standingEyeHeight * movement.transform.lossyScale.y;
        soleHeight = Mathf.Lerp(soleHeight, target, 1f - Mathf.Exp(-heightSmoothing * Time.deltaTime));
        position.y = soleHeight;
        transform.SetPositionAndRotation(position, Quaternion.Euler(0f, movement.orientation.eulerAngles.y, 0f));

        if (onFloor && !wasOnFloor) PlayLanding();
        fallSpeed = onFloor ? 0f : -body.linearVelocity.y;

        FeedLocomotion();
        ChooseState();
    }

    // World height of the floor the player stands on. While crouching shrinks the capsule around its centre the
    // capsule leaves the floor for a moment; the legs still reach it, so the ray decides instead of Movement.grounded.
    private bool TryGetFloor(out float height)
    {
        height = 0f;
        if (IsVaulting || IsWallRunning) return false;
        if (!movement.grounded && body.linearVelocity.y > jumpSpeed) return false;
        if (!Physics.Raycast(view.position, Vector3.down, out RaycastHit hit, standingEyeHeight + floorReach, groundMask, QueryTriggerInteraction.Ignore)) return false;

        height = hit.point.y;
        return true;
    }

    private void FeedLocomotion()
    {
        float crouch = Mathf.InverseLerp(standingEyeHeight, crouchedEyeHeight, viewHeight - soleHeight);
        Vector3 target = transform.InverseTransformDirection(body.linearVelocity);
        velocity = Vector3.Lerp(velocity, target, 1f - Mathf.Exp(-velocitySmoothing * Time.deltaTime));

        float pitch = Mathf.DeltaAngle(0f, view.eulerAngles.x);
        animator.SetFloat(VelocityX, velocity.x);
        animator.SetFloat(VelocityZ, velocity.z);
        animator.SetFloat(Crouch, crouch);
        animator.SetFloat(Rate, ClipRate(crouch));
        animator.SetFloat(LookDown, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(lookDownStart, lookDownFull, pitch)));
        animator.SetFloat(Vault, parkour != null ? parkour.VaultProgress : 0f);
    }

    // The blend trees match any speed up to their fastest clip; beyond it the clip plays faster, so planted feet stay still
    private float ClipRate(float crouch)
    {
        float speed = new Vector2(velocity.x, velocity.z).magnitude;
        if (IsWallRunning) return speed / wallrunClipSpeed;

        return Mathf.Max(speed / Mathf.Lerp(runClipSpeed, crouchClipSpeed, crouch), 1f);
    }

    private void ChooseState()
    {
        int next;
        float blend = stateBlend;
        if (IsVaulting)
        {
            next = VaultState;
            blend = vaultBlend;
        }
        else if (IsWallRunning) next = movement.IsWallOnRight ? WallrunR : WallrunL;
        else if (onFloor) next = movement.isSliding && movement.crouching ? Slide : Ground;
        else if (state == Jump || state == Fall) next = state;
        else next = body.linearVelocity.y > jumpSpeed ? Jump : Fall;

        if (next == state) return;
        state = next;
        animator.CrossFadeInFixedTime(state, blend, BaseLayer);
    }

    private void PlayLanding()
    {
        if (fallSpeed < minLandSpeed) return;
        animator.SetLayerWeight(LandLayer, Mathf.InverseLerp(0f, fullLandSpeed, fallSpeed));
        animator.Play(Land, LandLayer, 0f);
    }

    private bool IsVaulting => parkour != null && parkour.isVaulting;
    private bool IsWallRunning => movement.isWallRunning && !movement.grounded;
}
