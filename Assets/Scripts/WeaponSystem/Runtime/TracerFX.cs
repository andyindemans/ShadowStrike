using UnityEngine;
using UnityEngine.Rendering;

// Scene-wide host for tracer rounds. Every round is a streak from the muzzle to its head plus a disc on the head, in a
// shared mesh; the Tracer shader turns both to the camera and draws them. Hitscan rounds fly to their known end at the
// profile's speed, projectiles are followed until they stop. Runs after the arms (100): only then is the muzzle where the
// camera sees it, so that is when a new round takes its start point.
[DefaultExecutionOrder(110)]
public class TracerFX : MonoBehaviour
{
    private const int Capacity = 96;        // the oldest round is replaced beyond this
    private const int VerticesPerRound = 8; // four for the streak, four for the head
    private const int IndicesPerRound = 12;
    private const float MinReach = 0.25f;   // m; shorter paths (muzzle against a wall) show no tracer

    private static readonly VertexAttributeDescriptor[] Layout =
    {
        new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
        new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
        new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.Float32, 4),
        new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
        new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 3),
    };

    private const MeshUpdateFlags NoChecks =
        MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;

    private static readonly Bounds Everywhere = new Bounds(Vector3.zero, Vector3.one * 10000f);

    private static TracerFX instance;

    private struct Vertex
    {
        public Vector3 position;
        public Vector3 axis;
        public Color color;
        public Vector4 shape;               // side, corner along the head disc (0 on the streak), distance from the muzzle, distance flown
        public Vector3 size;                // width, streak length, trail length
    }

    private struct Round
    {
        public bool alive;
        public Transform exit;              // null once the start point is taken
        public Projectile projectile;       // null for hitscan and once it stopped
        public Vector3 heading;             // launch direction of the projectile; pellets spin once they touch
        public Vector3 start;
        public Vector3 end;
        public float flown;                 // keeps growing past the end, which drains the streak into the impact
        public TracerProfile profile;
    }

    //Runtime #====================#
    private readonly Round[] rounds = new Round[Capacity];
    private readonly Vertex[] vertices = new Vertex[Capacity * VerticesPerRound];
    private System.Action<Projectile, Vector3> stopHandler;
    private Mesh mesh;
    private MeshRenderer meshRenderer;
    private int next;

    public static void Prepare(Material material)
    {
        if (instance != null || material == null) return;
        instance = new GameObject("TracerFX").AddComponent<TracerFX>();
        instance.Build(material);
    }

    public static void Fire(Transform exit, Vector3 end, in TracerProfile profile)
    {
        if (instance != null) instance.Add(exit, end, null, profile);
    }

    public static void Follow(Transform exit, Projectile projectile, in TracerProfile profile)
    {
        if (instance == null) return;
        instance.Add(exit, projectile.transform.position, projectile, profile);
        projectile.OnStopped += instance.stopHandler;
    }

    private void Build(Material material)
    {
        stopHandler = HandleStopped;

        mesh = new Mesh { name = "Tracers" };
        mesh.MarkDynamic();
        mesh.SetVertexBufferParams(vertices.Length, Layout);
        var indices = new ushort[Capacity * IndicesPerRound];
        mesh.SetIndexBufferParams(indices.Length, IndexFormat.UInt16);
        for (int quad = 0; quad < Capacity * 2; quad++)
        {
            int v = quad * 4, t = quad * 6;
            indices[t] = (ushort)v;
            indices[t + 1] = indices[t + 4] = (ushort)(v + 1);
            indices[t + 2] = indices[t + 3] = (ushort)(v + 2);
            indices[t + 5] = (ushort)(v + 3);
        }
        mesh.SetIndexBufferData(indices, 0, 0, indices.Length);
        mesh.bounds = Everywhere;

        gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        meshRenderer = gameObject.AddComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = material;
        meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        meshRenderer.enabled = false;
    }

    private void OnDestroy()
    {
        Destroy(mesh);
    }

    private void Add(Transform exit, Vector3 end, Projectile projectile, in TracerProfile profile)
    {
        rounds[next] = new Round
        {
            alive = true,
            exit = exit,
            projectile = projectile,
            heading = projectile != null ? projectile.transform.forward : Vector3.zero,
            start = exit.position,
            end = end,
            profile = profile,
        };
        next = (next + 1) % Capacity;
    }

    private void HandleStopped(Projectile projectile, Vector3 point)
    {
        for (int i = 0; i < Capacity; i++)
        {
            if (!rounds[i].alive || !ReferenceEquals(rounds[i].projectile, projectile)) continue;
            rounds[i].projectile = null;
            rounds[i].end = point;
            return;
        }
    }

    private void LateUpdate()
    {
        int count = 0;
        for (int i = 0; i < Capacity; i++)
        {
            if (!rounds[i].alive) continue;
            if (Advance(ref rounds[i])) WriteRound(rounds[i], count++);
            else rounds[i] = default;
        }

        meshRenderer.enabled = count > 0;
        if (count == 0) return;
        mesh.SetVertexBufferData(vertices, 0, 0, count * VerticesPerRound, 0, NoChecks);
        mesh.SetSubMesh(0, new SubMeshDescriptor(0, count * IndicesPerRound) { bounds = Everywhere }, NoChecks);
    }

    // False once the round has faded or has nothing to show.
    private static bool Advance(ref Round round)
    {
        TracerProfile profile = round.profile;
        bool inFlight = round.projectile != null;
        bool leaving = round.exit != null;
        if (leaving) round.start = round.exit.position;
        if (inFlight) round.end = HeadOf(round);

        if (leaving)
        {
            if (!inFlight && Vector3.Dot(round.end - round.start, round.exit.forward) < MinReach) return false;
            round.exit = null;
            round.flown = profile.length;
            return true;
        }

        float reach = Vector3.Distance(round.start, round.end);
        if (inFlight)
        {
            round.flown = Mathf.Max(round.flown, reach);
            return true;
        }

        round.projectile = null;
        round.flown += profile.speed * Time.deltaTime;
        return round.flown - reach < Mathf.Max(profile.length, profile.speed * profile.fadeTime);
    }

    // A projectile has barely moved on its first frames, so its streak starts out at full length like a hitscan round's.
    private static Vector3 HeadOf(in Round round)
    {
        Vector3 position = round.projectile.transform.position;
        float length = round.profile.length;
        return (position - round.start).sqrMagnitude > length * length ? position : round.start + round.heading * length;
    }

    private void WriteRound(in Round round, int slot)
    {
        TracerProfile profile = round.profile;
        Vector3 path = round.end - round.start;
        float reach = path.magnitude;
        Vector3 axis = reach > 1e-4f ? path / reach : Vector3.forward;
        float drawn = Mathf.Min(round.flown, reach);

        var vertex = new Vertex
        {
            axis = axis,
            color = profile.color.linear,
            size = new Vector3(profile.width, profile.length, profile.speed * profile.fadeTime),
        };
        for (int i = 0; i < VerticesPerRound; i++)
        {
            float distance = i < 2 ? 0f : drawn;
            float corner = i < 4 ? 0f : i < 6 ? -1f : 1f;
            vertex.position = round.start + axis * distance;
            vertex.shape = new Vector4(i % 2 == 0 ? -1f : 1f, corner, distance, round.flown);
            vertices[slot * VerticesPerRound + i] = vertex;
        }
    }
}
