using UnityEngine;

// Animation bridge of an enemy: feeds the agent's real speed to the locomotion clips so the feet do not slide, and
// plays the reactions Enemy reports. The Animator is the only writer of the bones until the enemy dies; this script only
// moves the model as a whole, up or down onto the floor.
public class EnemyAnimation : MonoBehaviour
{
    //Animator conventions #=========#
    public const string ParamSpeed = "Speed";        // m/s
    public const string ParamRate = "Rate";          // playback speed of the moving clips
    public const string ParamHitX = "HitX";          // +1: struck on the robot's right
    public const string ParamHitZ = "HitZ";          // +1: shot from the front
    public const string StateLocomotion = "Locomotion";
    public const string StateFall = "Fall";
    public const string StateStaggerL = "Stagger_L";
    public const string StateStaggerR = "Stagger_R";
    public const string StateFlinch = "Flinch";
    public const string StateBuckleL = "Buckle_L";
    public const string StateBuckleR = "Buckle_R";
    private const int BaseLayer = 0;
    private const int HitLayer = 1;                  // additive

    //Refs #=======================#
    public Enemy enemy;
    public Animator animator;
    public Renderer eyes;
    public Material eyesOffMaterial;
    public int eyesMaterialIndex = 1;

    //Config #=====================#
    public float runClipSpeed = 3.5f;                // m/s the clips were authored at
    public float crawlClipSpeed = 1f;
    public float speedSmoothing = 12f;
    public float reactionBlend = 0.05f;              // s
    public float fallBlend = 0.1f;
    public float minFlinchWeight = 0.45f;
    public float fullFlinchDamage = 50f;
    public float hitSideWidth = 0.15f;               // m off the centre line that counts as fully to one side
    public LayerMask groundMask = 201;               // Default, Ground, Wall, Vault
    public float groundProbe = 0.4f;                 // m above and below the NavMesh the floor is looked for
    public float groundSmoothing = 15f;

    //Runtime #====================#
    private float speed;

    private void Awake()
    {
        if (enemy == null) enemy = GetComponentInParent<Enemy>();
        if (animator == null) animator = GetComponentInChildren<Animator>();
    }

    private void OnEnable()
    {
        enemy.OnHit += PlayHit;
        enemy.OnLimbLost += PlayStagger;
        enemy.OnCrawlStarted += PlayFall;
        enemy.OnDied += Stop;
    }

    private void OnDisable()
    {
        enemy.OnHit -= PlayHit;
        enemy.OnLimbLost -= PlayStagger;
        enemy.OnCrawlStarted -= PlayFall;
        enemy.OnDied -= Stop;
    }

    private void Start()
    {
        animator.Play(StateLocomotion, BaseLayer, Random.value);
        StandOnFloor(1f);
    }

    private void Update()
    {
        if (enemy.IsDead) return;

        Vector3 velocity = enemy.Velocity;
        velocity.y = 0f;
        speed = Mathf.Lerp(speed, velocity.magnitude, 1f - Mathf.Exp(-speedSmoothing * Time.deltaTime));

        animator.SetFloat(ParamSpeed, speed);
        animator.SetFloat(ParamRate, enemy.IsCrawling ? CrawlRate() : Mathf.Max(speed / runClipSpeed, 1f));
        StandOnFloor(1f - Mathf.Exp(-groundSmoothing * Time.deltaTime));
    }

    //The NavMesh lies a few centimetres off the real floor, more on ramps and steps
    private void StandOnFloor(float blend)
    {
        Vector3 root = transform.position;
        bool found = Physics.Raycast(root + Vector3.up * groundProbe, Vector3.down, out RaycastHit hit, groundProbe * 2f, groundMask, QueryTriggerInteraction.Ignore);
        float offset = found ? hit.point.y - root.y : 0f;

        Transform model = animator.transform;
        model.localPosition = new Vector3(0f, Mathf.Lerp(model.localPosition.y, offset, blend), 0f);
    }

    //The idle clip shares the rate, so it runs at normal speed when the enemy is not moving
    private float CrawlRate()
    {
        return speed > 0.1f ? speed / crawlClipSpeed : 1f;
    }

    private void PlayHit(EnemyBodyPart part, Vector3 point, Vector3 direction, float damage)
    {
        animator.SetLayerWeight(HitLayer, Mathf.Lerp(minFlinchWeight, 1f, damage / fullFlinchDamage));

        if (!enemy.IsCrawling && (part.limb & EnemyLimbs.Legs) != 0)
        {
            React(part.limb == EnemyLimbs.LeftLeg ? StateBuckleL : StateBuckleR);
            return;
        }

        animator.SetFloat(ParamHitX, Mathf.Clamp(transform.InverseTransformPoint(point).x / hitSideWidth, -1f, 1f));
        animator.SetFloat(ParamHitZ, transform.InverseTransformDirection(direction).z < 0f ? 1f : -1f);
        React(StateFlinch);
    }

    private void React(string state)
    {
        animator.CrossFadeInFixedTime(state, reactionBlend, HitLayer, 0f);
    }

    private void PlayStagger(EnemyLimbs limb)
    {
        if (enemy.IsCrawling) return;
        animator.CrossFadeInFixedTime(limb == EnemyLimbs.LeftArm ? StateStaggerL : StateStaggerR, reactionBlend, BaseLayer, 0f);
    }

    private void PlayFall()
    {
        animator.CrossFadeInFixedTime(StateFall, fallBlend, BaseLayer, 0f);
    }

    private void Stop(Enemy _)
    {
        animator.enabled = false;
        if (eyes == null || eyesOffMaterial == null) return;

        Material[] materials = eyes.sharedMaterials;
        if (eyesMaterialIndex >= materials.Length) return;
        materials[eyesMaterialIndex] = eyesOffMaterial;
        eyes.sharedMaterials = materials;
    }
}
