using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Scene-wide host for what brick walls throw off: dust, grit and a ring pool of rigidbodies for bricks, mortared
// clumps and fragments. Built at load by the first BrickWall and destroyed with the scene. Clumps are queued and
// launched a few per frame, so a blast does not stall.
[DefaultExecutionOrder(20)]
public class BrickFX : MonoBehaviour
{
    private const int FragmentMeshCount = 8;
    private const int IgnoreRaycastLayer = 2;
    private const float ColliderFill = 0.9f;        // keeps fresh debris clear of the bricks around it

    private static readonly int SootId = Shader.PropertyToID("_Soot");
    private static BrickFX instance;

    //Refs #=======================#
    public Movement movement;

    //Runtime #====================#
    private class Debris
    {
        public GameObject host;
        public Rigidbody body;
        public MeshFilter filter;
        public MeshRenderer renderer;
        public BoxCollider[] boxes;
        public Mesh ownMesh;                        // for clumps; single bricks share theirs
    }

    private class Job
    {
        public readonly List<BrickUnit> clump = new List<BrickUnit>();
        public BrickMaterial material;
        public Material[] surfaces;
        public Transform wall;
        public Vector2 corner;
        public Vector3 velocity;
        public Vector3 spin;
        public float soot;
    }

    private readonly BrickMeshBuilder builder = new BrickMeshBuilder();
    private readonly Dictionary<int, Mesh> brickMeshes = new Dictionary<int, Mesh>();
    private readonly Mesh[] fragmentMeshes = new Mesh[FragmentMeshCount];
    private readonly List<BrickUnit> singleClump = new List<BrickUnit>(1);
    private readonly Queue<Job> jobs = new Queue<Job>();
    private readonly Stack<Job> spareJobs = new Stack<Job>();
    private ParticleSystem dust;
    private ParticleSystem grit;
    private Debris[] pool;
    private Collider[] playerColliders;
    private MaterialPropertyBlock block;
    private int next;

    public static BrickFX For(BrickMaterial material)
    {
        if (instance == null)
        {
            instance = new GameObject("BrickFX").AddComponent<BrickFX>();
            instance.Build(material);
        }
        return instance;
    }

    private void OnDestroy()
    {
        foreach (Mesh mesh in brickMeshes.Values) Destroy(mesh);
        for (int i = 0; i < fragmentMeshes.Length; i++) Destroy(fragmentMeshes[i]);
        if (pool == null) return;
        for (int i = 0; i < pool.Length; i++) Destroy(pool[i].ownMesh);
    }

    private void Build(BrickMaterial material)
    {
        if (movement == null) movement = FindAnyObjectByType<Movement>();
        playerColliders = movement != null ? movement.GetComponents<Collider>() : System.Array.Empty<Collider>();
        block = new MaterialPropertyBlock();

        dust = CreateParticles("Dust", material.dustMaterial, 0.05f, 3f, true);
        grit = CreateParticles("Grit", material.dustMaterial, 1f, 0.3f, false);

        for (int i = 0; i < fragmentMeshes.Length; i++)
        {
            fragmentMeshes[i] = new Mesh { name = "BrickFragment" };
            builder.BuildFragment(i + 1, fragmentMeshes[i]);
        }
        for (int slot = 0; slot < BrickWallGrid.StretcherSlots; slot++)
        {
            SingleMesh(new BrickUnit { width = 2, height = 1, kind = BrickKind.Stretcher, slot = slot });
        }

        pool = new Debris[Mathf.Max(1, material.debrisPoolSize)];
        for (int i = 0; i < pool.Length; i++) pool[i] = CreateDebris();
    }

    public void QueueClump(BrickMaterial material, Material[] surfaces, List<BrickUnit> clump, Transform wall, Vector2 corner, Vector3 velocity, Vector3 spin, float soot)
    {
        Job job = spareJobs.Count > 0 ? spareJobs.Pop() : new Job();
        job.clump.Clear();
        job.clump.AddRange(clump);
        job.material = material;
        job.surfaces = surfaces;
        job.wall = wall;
        job.corner = corner;
        job.velocity = velocity;
        job.spin = spin;
        job.soot = soot;
        jobs.Enqueue(job);
    }

    private void LateUpdate()
    {
        for (int launched = 0; jobs.Count > 0 && launched < jobs.Peek().material.maxLaunchesPerFrame; launched++)
        {
            Job job = jobs.Dequeue();
            if (job.wall != null) LaunchClump(job);
            spareJobs.Push(job);
        }
    }

    private void LaunchClump(Job job)
    {
        Debris debris = Next();
        List<BrickUnit> clump = job.clump;

        Mesh mesh;
        Vector2 center;
        Vector3 size;
        if (clump.Count == 1 && !clump[0].IsConcrete)
        {
            BrickUnit unit = clump[0];
            mesh = SingleMesh(unit);
            size = new Vector3(unit.width * BrickWallGrid.CellWidth, BrickWallGrid.CourseHeight, BrickWallGrid.Depth);
            center = new Vector2((unit.column + unit.width * 0.5f) * BrickWallGrid.CellWidth, (unit.row + 0.5f) * BrickWallGrid.CourseHeight);
        }
        else
        {
            mesh = debris.ownMesh;
            builder.BuildClump(clump, mesh, out center, out size);
        }

        float volume = FitBoxes(debris, clump, center);
        float density = clump[0].IsConcrete ? job.material.concreteDensity : job.material.brickDensity;
        Vector3 position = job.wall.TransformPoint(center + job.corner);
        debris.renderer.shadowCastingMode = ShadowCastingMode.On;
        Activate(debris, mesh, job.surfaces, position, job.wall.rotation, Vector3.one, volume * density, job.velocity, job.spin, job.soot);
    }

    public void SpawnFragment(BrickMaterial material, Material[] surfaces, Vector3 position, Quaternion rotation, Vector3 velocity, float soot)
    {
        Debris debris = Next();
        Vector3 scale = new Vector3(Random.Range(0.8f, 1.6f), Random.Range(0.6f, 1f), Random.Range(0.7f, 1.2f))
            * Random.Range(material.fragmentSizeRange.x, material.fragmentSizeRange.y);

        debris.boxes[0].center = Vector3.zero;
        debris.boxes[0].size = Vector3.one * 0.75f;
        for (int i = 0; i < debris.boxes.Length; i++) debris.boxes[i].enabled = i == 0;

        debris.renderer.shadowCastingMode = ShadowCastingMode.Off;
        float mass = scale.x * scale.y * scale.z * 0.5f * material.brickDensity;
        Activate(debris, fragmentMeshes[Random.Range(0, fragmentMeshes.Length)], surfaces, position, rotation, scale, mass, velocity,
            Random.onUnitSphere * (material.launchSpin * Random.Range(1f, 2.5f)), soot);
    }

    public void EmitBlast(BrickMaterial material, Vector3 point, Vector3 outward)
    {
        EmitDust(material, point + outward * 0.15f, outward, 1f, material.dustPerBlast * 2 / 3, 1f);
        EmitDust(material, point - outward * 0.15f, -outward, 1.1f, material.dustPerBlast / 3, 0.6f);

        var emit = new ParticleSystem.EmitParams();
        for (int i = 0; i < material.gritPerBlast; i++)
        {
            Vector3 heading = ((i % 4 == 0 ? -outward : outward) + Random.insideUnitSphere * 0.9f).normalized;
            emit.position = point + Random.insideUnitSphere * 0.4f;
            emit.velocity = heading * (material.gritSpeed * Random.Range(0.3f, 1.2f));
            emit.startSize = Random.Range(material.gritSizeRange.x, material.gritSizeRange.y);
            emit.startLifetime = Random.Range(0.6f, 1.6f);
            emit.startColor = material.gritColor * Random.Range(0.8f, 1.3f);
            grit.Emit(emit, 1);
        }
    }

    public void EmitDust(BrickMaterial material, Vector3 position, Vector3 direction, float spread, int count, float speedScale)
    {
        var emit = new ParticleSystem.EmitParams();
        for (int i = 0; i < count; i++)
        {
            Vector3 heading = (direction + Random.insideUnitSphere * spread).normalized;
            emit.position = position + Random.insideUnitSphere * (0.35f * speedScale + 0.05f);
            emit.velocity = heading * (material.dustSpeed * speedScale * Random.Range(0.2f, 1f));
            emit.startSize = Random.Range(material.dustSizeRange.x, material.dustSizeRange.y) * Mathf.Lerp(0.6f, 1f, speedScale);
            emit.startLifetime = Random.Range(material.dustLifetimeRange.x, material.dustLifetimeRange.y);
            emit.startColor = material.dustColor * Random.Range(0.9f, 1.08f);
            emit.rotation = Random.Range(0f, 360f);
            emit.angularVelocity = Random.Range(-30f, 30f);
            dust.Emit(emit, 1);
        }
    }

    private Mesh SingleMesh(BrickUnit unit)
    {
        bool stretcher = unit.kind == BrickKind.Stretcher;
        bool half = !stretcher && unit.snappedSide != 0;
        int key = stretcher ? unit.slot : half ? 1000 + unit.slot * 2 + unit.slotCell : 2000 + unit.slot;
        if (brickMeshes.TryGetValue(key, out Mesh mesh)) return mesh;

        unit.column = 0;
        unit.row = 0;
        unit.damage = 0.3f;
        unit.seed = key * 7919 + 17;
        mesh = new Mesh { name = "Brick" };
        singleClump.Clear();
        singleClump.Add(unit);
        builder.BuildClump(singleClump, mesh, out _, out _);
        brickMeshes.Add(key, mesh);
        return mesh;
    }

    // One box per course; returns the volume of the bricks
    private static float FitBoxes(Debris debris, List<BrickUnit> clump, Vector2 center)
    {
        int lowest = int.MaxValue;
        float cells = 0f;
        for (int i = 0; i < clump.Count; i++)
        {
            lowest = Mathf.Min(lowest, clump[i].row);
            cells += clump[i].width * clump[i].height;
        }

        for (int b = 0; b < debris.boxes.Length; b++)
        {
            int left = int.MaxValue, right = int.MinValue;
            for (int i = 0; i < clump.Count; i++)
            {
                if (lowest + b < clump[i].row || lowest + b >= clump[i].row + clump[i].height) continue;
                left = Mathf.Min(left, clump[i].column);
                right = Mathf.Max(right, clump[i].column + clump[i].width);
            }

            BoxCollider box = debris.boxes[b];
            box.enabled = right > left;
            if (!box.enabled) continue;
            box.center = new Vector3((left + right) * 0.5f * BrickWallGrid.CellWidth - center.x, (lowest + b + 0.5f) * BrickWallGrid.CourseHeight - center.y, 0f);
            box.size = new Vector3((right - left) * BrickWallGrid.CellWidth, BrickWallGrid.CourseHeight, BrickWallGrid.Depth) * ColliderFill;
        }
        return cells * BrickWallGrid.CellWidth * BrickWallGrid.CourseHeight * BrickWallGrid.Depth;
    }

    private Debris Next()
    {
        Debris debris = pool[next];
        next = (next + 1) % pool.Length;
        debris.host.SetActive(false);
        return debris;
    }

    private void Activate(Debris debris, Mesh mesh, Material[] surfaces, Vector3 position, Quaternion rotation, Vector3 scale, float mass, Vector3 velocity, Vector3 spin, float soot)
    {
        Transform t = debris.host.transform;
        t.SetPositionAndRotation(position, rotation);
        t.localScale = scale;
        debris.filter.sharedMesh = mesh;
        debris.renderer.sharedMaterials = surfaces;
        block.SetFloat(SootId, Mathf.Clamp01(soot));
        debris.renderer.SetPropertyBlock(block);
        debris.host.SetActive(true);

        for (int i = 0; i < debris.boxes.Length; i++)
        {
            if (debris.boxes[i].enabled) IgnorePlayer(debris.boxes[i]);
        }
        debris.body.mass = Mathf.Max(0.02f, mass);
        debris.body.linearVelocity = velocity;
        debris.body.angularVelocity = spin;
    }

    //Debris spawns at walls the player may be pressed against, where a contact would shove or ground them
    private void IgnorePlayer(Collider debris)
    {
        for (int i = 0; i < playerColliders.Length; i++)
        {
            if (playerColliders[i] != null) Physics.IgnoreCollision(debris, playerColliders[i]);
        }
    }

    private Debris CreateDebris()
    {
        var host = new GameObject("BrickDebris") { layer = IgnoreRaycastLayer };
        host.SetActive(false);
        host.transform.SetParent(transform, false);

        var debris = new Debris
        {
            host = host,
            filter = host.AddComponent<MeshFilter>(),
            renderer = host.AddComponent<MeshRenderer>(),
            boxes = new BoxCollider[BrickWallGrid.ClumpCourses],
            ownMesh = new Mesh { name = "BrickClump" },
        };
        for (int i = 0; i < debris.boxes.Length; i++) debris.boxes[i] = host.AddComponent<BoxCollider>();

        debris.body = host.AddComponent<Rigidbody>();
        debris.body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        debris.body.interpolation = RigidbodyInterpolation.Interpolate;
        debris.body.maxAngularVelocity = 30f;
        debris.body.angularDamping = 0.4f;
        debris.body.maxDepenetrationVelocity = 2f;
        return debris;
    }

    private ParticleSystem CreateParticles(string systemName, Material material, float gravity, float drag, bool billow)
    {
        var host = new GameObject(systemName);
        host.transform.SetParent(transform, false);
        var system = host.AddComponent<ParticleSystem>();
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = system.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 1500;
        main.gravityModifier = gravity;

        var emission = system.emission;
        emission.enabled = false;
        var shape = system.shape;
        shape.enabled = false;

        var limit = system.limitVelocityOverLifetime;
        limit.enabled = true;
        limit.limit = 1000f;
        limit.drag = drag;

        var fade = new Gradient();
        fade.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            billow
                ? new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.05f), new GradientAlphaKey(0.5f, 0.45f), new GradientAlphaKey(0f, 1f) }
                : new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) });
        var color = system.colorOverLifetime;
        color.enabled = true;
        color.color = new ParticleSystem.MinMaxGradient(fade);

        if (billow)
        {
            var sizeOverLifetime = system.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.35f, 1f, 1f));

            var noise = system.noise;
            noise.enabled = true;
            noise.strength = 0.35f;
            noise.frequency = 0.5f;
            noise.scrollSpeed = 0.25f;
            noise.damping = true;
        }

        var renderer = host.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.sortMode = ParticleSystemSortMode.Distance;
        renderer.maxParticleSize = 0.8f;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;

        system.Play();
        return system;
    }
}
