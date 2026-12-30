using UnityEngine;

// Spawns what a weapon leaves behind: a casing per shot and the magazine dropped by an empty reload.
// Sits on the weapon root next to the Animator, which calls DropMagazine through an animation event.
public class WeaponDebris : MonoBehaviour
{
    public const string EjectionPortName = "EjectionPort";

    //Refs #=======================#
    public Weapon weapon;
    public Movement movement;
    public Transform ejectionPort;
    public Transform magazine;

    //Config #=====================#
    public Rigidbody casingPrefab;
    public int casingPoolSize = 30;
    public Vector3 casingVelocity = new Vector3(2.4f, 1.3f, -0.5f);        // in ejectionPort space
    public float casingSpin = 30f;                                         // rad/s
    public float velocityJitter = 0.25f;
    public Rigidbody droppedMagazinePrefab;
    public Vector3 magazineTossVelocity = new Vector3(-0.8f, -0.6f, 0.4f); // in weapon space
    public float magazineSpin = 6f;                                        // rad/s
    public float droppedMagazineLifetime = 30f;

    //Runtime #====================#
    private Rigidbody playerBody;
    private Collider[] playerColliders;
    private Rigidbody[] casings;
    private Collider[] casingColliders;
    private int nextCasing;

    private void Awake()
    {
        if (weapon == null) weapon = GetComponentInParent<Weapon>();
        if (movement == null) movement = GetComponentInParent<Movement>();
        if (movement == null) movement = FindFirstObjectByType<Movement>();
        if (ejectionPort == null) ejectionPort = transform.Find(EjectionPortName);

        playerBody = movement != null ? movement.GetComponent<Rigidbody>() : null;
        playerColliders = movement != null ? movement.GetComponents<Collider>() : System.Array.Empty<Collider>();

        BuildCasingPool();
    }

    private void OnEnable()
    {
        if (weapon != null) weapon.OnFired += EjectCasing;
    }

    private void OnDisable()
    {
        if (weapon != null) weapon.OnFired -= EjectCasing;
    }

    private void OnDestroy()
    {
        if (casings == null) return;
        for (int i = 0; i < casings.Length; i++)
        {
            if (casings[i] != null) Destroy(casings[i].gameObject);
        }
    }

    private void BuildCasingPool()
    {
        if (casingPrefab == null || ejectionPort == null || casingPoolSize <= 0) return;

        casings = new Rigidbody[casingPoolSize];
        casingColliders = new Collider[casingPoolSize];
        for (int i = 0; i < casings.Length; i++)
        {
            casings[i] = Instantiate(casingPrefab);
            casings[i].maxAngularVelocity = casingSpin;
            casingColliders[i] = casings[i].GetComponent<Collider>();
            casings[i].gameObject.SetActive(false);
        }
    }

    private void EjectCasing()
    {
        if (casings == null) return;

        Rigidbody casing = casings[nextCasing];
        Collider casingCollider = casingColliders[nextCasing];
        nextCasing = (nextCasing + 1) % casings.Length;

        casing.transform.SetPositionAndRotation(ejectionPort.position, ejectionPort.rotation);
        casing.gameObject.SetActive(true);
        IgnorePlayer(casingCollider);
        Launch(casing, ejectionPort.TransformDirection(casingVelocity), casingSpin);
    }

    // Called by an animation event on the empty-reload clip, at the moment the hand lets go of the magazine
    public void DropMagazine()
    {
        if (droppedMagazinePrefab == null || magazine == null) return;

        Rigidbody dropped = Instantiate(droppedMagazinePrefab, magazine.position, magazine.rotation);
        IgnorePlayer(dropped.GetComponent<Collider>());
        Launch(dropped, transform.TransformDirection(magazineTossVelocity), magazineSpin);
        Destroy(dropped.gameObject, droppedMagazineLifetime);
    }

    //Debris spawns inside the player's capsule, where a contact would shove it away and ground the player mid-air
    private void IgnorePlayer(Collider debris)
    {
        if (debris == null) return;
        for (int i = 0; i < playerColliders.Length; i++)
        {
            Physics.IgnoreCollision(debris, playerColliders[i]);
        }
    }

    private void Launch(Rigidbody body, Vector3 velocity, float spin)
    {
        Vector3 inherited = playerBody != null ? playerBody.linearVelocity : Vector3.zero;
        body.linearVelocity = inherited + velocity * Random.Range(1f - velocityJitter, 1f + velocityJitter);
        body.angularVelocity = Random.onUnitSphere * spin;
    }
}
