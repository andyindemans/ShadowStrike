using UnityEngine;

// Scene-wide host for what drywall throws off: gypsum dust, grit and a ring pool of chunk rigidbodies.
// Created by the first panel that takes damage, configured from that panel's DrywallMaterial, and destroyed with the scene.
public class DrywallFX : MonoBehaviour
{
    private const int ShardMeshCount = 6;
    private const int IgnoreRaycastLayer = 2;

    private static DrywallFX instance;

    //Refs #=======================#
    public Movement movement;

    //Runtime #====================#
    private ParticleSystem dust;
    private ParticleSystem grit;
    private Mesh[] shardMeshes;
    private Rigidbody[] chunks;
    private Collider[] chunkColliders;
    private MeshFilter[] chunkFilters;
    private MeshRenderer[] chunkRenderers;
    private Collider[] playerColliders;
    private MaterialPropertyBlock chunkBlock;
    private int nextChunk;

    public static DrywallFX For(DrywallMaterial material)
    {
        if (instance == null)
        {
            instance = new GameObject("DrywallFX").AddComponent<DrywallFX>();
            instance.Build(material);
        }
        return instance;
    }

    private void OnDestroy()
    {
        if (shardMeshes == null) return;
        for (int i = 0; i < shardMeshes.Length; i++) Destroy(shardMeshes[i]);
    }

    private void Build(DrywallMaterial material)
    {
        if (movement == null) movement = FindAnyObjectByType<Movement>();
        playerColliders = movement != null ? movement.GetComponents<Collider>() : System.Array.Empty<Collider>();

        dust = CreateParticles("Dust", material.dustMaterial, 0.04f, 3.5f, true);
        grit = CreateParticles("Grit", material.dustMaterial, 1f, 0.4f, false);

        shardMeshes = new Mesh[ShardMeshCount];
        for (int i = 0; i < shardMeshes.Length; i++) shardMeshes[i] = BuildShardMesh();

        chunkBlock = new MaterialPropertyBlock();
        BuildChunkPool(Mathf.Max(0, material.chunkPoolSize));
    }

    public void EmitImpact(DrywallMaterial material, Vector3 entryPoint, Vector3 entryNormal, Vector3 exitPoint, Vector3 shotDirection)
    {
        EmitDust(material, exitPoint + shotDirection * 0.03f, shotDirection, 0.55f, material.exitDustPerHit, 1f);
        EmitDust(material, entryPoint + entryNormal * 0.03f, entryNormal, 0.8f, material.entryDustPerHit, 0.4f);
        EmitGrit(material, exitPoint, shotDirection, material.gritPerHit);
    }

    public void EmitDust(DrywallMaterial material, Vector3 position, Vector3 direction, float spread, int count, float speedScale)
    {
        var emit = new ParticleSystem.EmitParams();
        for (int i = 0; i < count; i++)
        {
            Vector3 heading = (direction + Random.insideUnitSphere * spread).normalized;
            emit.position = position + Random.insideUnitSphere * 0.02f;
            emit.velocity = heading * (material.dustSpeed * speedScale * Random.Range(0.3f, 1f));
            emit.startSize = Random.Range(material.dustSizeRange.x, material.dustSizeRange.y);
            emit.startLifetime = Random.Range(material.dustLifetimeRange.x, material.dustLifetimeRange.y);
            emit.startColor = material.dustColor * Random.Range(0.92f, 1.05f);
            emit.rotation = Random.Range(0f, 360f);
            emit.angularVelocity = Random.Range(-40f, 40f);
            dust.Emit(emit, 1);
        }
    }

    public void EmitGrit(DrywallMaterial material, Vector3 position, Vector3 direction, int count)
    {
        var emit = new ParticleSystem.EmitParams();
        for (int i = 0; i < count; i++)
        {
            Vector3 heading = (direction + Random.insideUnitSphere * 0.7f).normalized;
            emit.position = position;
            emit.velocity = heading * (material.gritSpeed * Random.Range(0.4f, 1.2f));
            emit.startSize = Random.Range(material.gritSizeRange.x, material.gritSizeRange.y);
            emit.startLifetime = Random.Range(0.6f, 1.4f);
            emit.startColor = material.gritColor;
            grit.Emit(emit, 1);
        }
    }

    public void SpawnChunk(DrywallMaterial material, Material surface, Vector4 paintedFaces, Vector3 position, Quaternion rotation, Vector3 scale, Vector3 velocity)
    {
        if (chunks.Length == 0) return;

        int i = nextChunk;
        nextChunk = (nextChunk + 1) % chunks.Length;

        Rigidbody body = chunks[i];
        GameObject chunk = body.gameObject;
        chunk.SetActive(false);
        chunk.transform.SetPositionAndRotation(position, rotation);
        chunk.transform.localScale = scale;
        chunkFilters[i].sharedMesh = shardMeshes[Random.Range(0, shardMeshes.Length)];
        chunkRenderers[i].sharedMaterial = surface;
        chunkBlock.SetVector(DrywallPanel.PaintedFacesId, paintedFaces);
        chunkRenderers[i].SetPropertyBlock(chunkBlock);
        chunk.SetActive(true);

        IgnorePlayer(chunkColliders[i]);
        body.mass = Mathf.Max(0.005f, scale.x * scale.y * scale.z * 0.6f * material.gypsumDensity);
        body.linearVelocity = velocity;
        body.angularVelocity = Random.onUnitSphere * (material.chunkSpin * Random.Range(0.3f, 1f));
    }

    //Debris spawns at walls the player may be pressed against (wallrun), where a contact would shove or ground them
    private void IgnorePlayer(Collider debris)
    {
        for (int i = 0; i < playerColliders.Length; i++)
        {
            if (playerColliders[i] != null) Physics.IgnoreCollision(debris, playerColliders[i]);
        }
    }

    private void BuildChunkPool(int poolSize)
    {
        chunks = new Rigidbody[poolSize];
        chunkColliders = new Collider[poolSize];
        chunkFilters = new MeshFilter[poolSize];
        chunkRenderers = new MeshRenderer[poolSize];

        for (int i = 0; i < poolSize; i++)
        {
            var chunk = new GameObject("DrywallChunk") { layer = IgnoreRaycastLayer };
            chunk.SetActive(false);
            chunk.transform.SetParent(transform, false);

            chunkFilters[i] = chunk.AddComponent<MeshFilter>();
            chunkRenderers[i] = chunk.AddComponent<MeshRenderer>();
            chunkRenderers[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var box = chunk.AddComponent<BoxCollider>();
            box.size = new Vector3(0.8f, 0.8f, 1f);
            chunkColliders[i] = box;

            var body = chunk.AddComponent<Rigidbody>();
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.maxAngularVelocity = 50f;
            chunks[i] = body;
        }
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
        main.maxParticles = 3000;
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
                ? new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.06f), new GradientAlphaKey(0.6f, 0.5f), new GradientAlphaKey(0f, 1f) }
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
            noise.frequency = 0.6f;
            noise.scrollSpeed = 0.3f;
            noise.damping = true;
        }

        var renderer = host.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.sortMode = ParticleSystemSortMode.Distance;
        renderer.maxParticleSize = 0.6f;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;

        system.Play();
        return system;
    }

    // An irregular plate in a unit square, extruded to z = +-0.5: painted faces on -z / +z, gypsum on the sides.
    private static Mesh BuildShardMesh()
    {
        int sides = Random.Range(5, 8);
        var outline = new Vector2[sides];
        float start = Random.value * Mathf.PI * 2f;
        for (int k = 0; k < sides; k++)
        {
            float angle = start + (k + Random.Range(-0.3f, 0.3f)) * Mathf.PI * 2f / sides;
            outline[k] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * Random.Range(0.3f, 0.5f);
        }

        int faceVertices = sides + 1;
        var vertices = new Vector3[faceVertices * 2 + sides * 4];
        var normals = new Vector3[vertices.Length];
        var tangents = new Vector4[vertices.Length];
        var uvs = new Vector2[vertices.Length];
        var triangles = new int[sides * 3 * 2 + sides * 6];
        int t = 0;

        for (int face = 0; face < 2; face++)
        {
            float z = face == 0 ? -0.5f : 0.5f;
            int baseIndex = face * faceVertices;
            vertices[baseIndex] = new Vector3(0f, 0f, z);
            for (int k = 0; k < sides; k++) vertices[baseIndex + 1 + k] = new Vector3(outline[k].x, outline[k].y, z);
            for (int k = 0; k < faceVertices; k++)
            {
                normals[baseIndex + k] = new Vector3(0f, 0f, z < 0f ? -1f : 1f);
                tangents[baseIndex + k] = new Vector4(1f, 0f, 0f, z < 0f ? -1f : 1f);
            }

            for (int k = 0; k < sides; k++)
            {
                int a = baseIndex + 1 + k;
                int b = baseIndex + 1 + (k + 1) % sides;
                triangles[t++] = baseIndex;
                triangles[t++] = face == 0 ? b : a;
                triangles[t++] = face == 0 ? a : b;
            }
        }

        int side = faceVertices * 2;
        for (int k = 0; k < sides; k++)
        {
            Vector2 a = outline[k];
            Vector2 b = outline[(k + 1) % sides];
            Vector2 edge = b - a;
            Vector3 normal = new Vector3(edge.y, -edge.x, 0f).normalized;

            int v = side + k * 4;
            vertices[v] = new Vector3(a.x, a.y, -0.5f);
            vertices[v + 1] = new Vector3(b.x, b.y, -0.5f);
            vertices[v + 2] = new Vector3(a.x, a.y, 0.5f);
            vertices[v + 3] = new Vector3(b.x, b.y, 0.5f);
            for (int n = 0; n < 4; n++)
            {
                normals[v + n] = normal;
                tangents[v + n] = new Vector4(0f, 0f, 1f, 1f);
            }

            triangles[t++] = v + 1;
            triangles[t++] = v + 3;
            triangles[t++] = v + 2;
            triangles[t++] = v + 1;
            triangles[t++] = v + 2;
            triangles[t++] = v;
        }

        for (int i = 0; i < vertices.Length; i++) uvs[i] = new Vector2(vertices[i].x + 0.5f, vertices[i].y + 0.5f);

        var mesh = new Mesh { name = "DrywallShard" };
        mesh.vertices = vertices;
        mesh.normals = normals;
        mesh.tangents = tangents;
        mesh.uv = uvs;
        mesh.triangles = triangles;
        mesh.RecalculateBounds();
        return mesh;
    }
}
