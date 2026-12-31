using UnityEngine;

// Scene-wide host for the sparks and smoke of a limb being torn off (particle systems built in code and fed with Emit).
// Built when the first enemy spawns, so nothing is created mid-fight.
public class EnemySeverFX : MonoBehaviour
{
    private static EnemySeverFX instance;

    //Config #=====================#
    public int sparkCount = 36;
    public int smokeCount = 5;

    //Runtime #====================#
    private ParticleSystem sparks;
    private ParticleSystem smoke;

    public static void Prepare(Material sparkMaterial, Material smokeMaterial)
    {
        if (instance != null || sparkMaterial == null || smokeMaterial == null) return;
        instance = new GameObject("EnemySeverFX").AddComponent<EnemySeverFX>();
        instance.Build(sparkMaterial, smokeMaterial);
    }

    public static void Play(Vector3 position, Vector3 direction)
    {
        if (instance != null) instance.Emit(position, direction);
    }

    private void Build(Material sparkMaterial, Material smokeMaterial)
    {
        sparks = CreateParticles("Sparks", sparkMaterial, 1f, 1.2f);
        SetFade(sparks, new[] { new GradientColorKey(new Color(1f, 0.9f, 0.6f), 0f), new GradientColorKey(new Color(1f, 0.4f, 0.1f), 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
        var sparkRenderer = sparks.GetComponent<ParticleSystemRenderer>();
        sparkRenderer.renderMode = ParticleSystemRenderMode.Stretch;
        sparkRenderer.velocityScale = 0.03f;
        sparkRenderer.lengthScale = 1.5f;

        smoke = CreateParticles("Smoke", smokeMaterial, -0.03f, 2.5f);
        SetFade(smoke, new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(0f, 1f) });
        var size = smoke.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.4f, 1f, 1f));
    }

    private void Emit(Vector3 position, Vector3 direction)
    {
        var emit = new ParticleSystem.EmitParams { position = position, startColor = Color.white };
        for (int i = 0; i < sparkCount; i++)
        {
            emit.velocity = (direction + Random.insideUnitSphere).normalized * Random.Range(1.5f, 7f);
            emit.startSize = Random.Range(0.006f, 0.016f);
            emit.startLifetime = Random.Range(0.25f, 0.8f);
            sparks.Emit(emit, 1);
        }

        emit.startColor = new Color(0.12f, 0.12f, 0.12f, 0.55f);
        for (int i = 0; i < smokeCount; i++)
        {
            emit.velocity = (direction + Random.insideUnitSphere) * Random.Range(0.2f, 0.8f);
            emit.startSize = Random.Range(0.12f, 0.3f);
            emit.startLifetime = Random.Range(0.6f, 1.4f);
            emit.rotation = Random.Range(0f, 360f);
            smoke.Emit(emit, 1);
        }
    }

    private ParticleSystem CreateParticles(string systemName, Material material, float gravity, float drag)
    {
        var host = new GameObject(systemName);
        host.transform.SetParent(transform, false);
        var system = host.AddComponent<ParticleSystem>();
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = system.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 1000;
        main.gravityModifier = gravity;

        var emission = system.emission;
        emission.enabled = false;
        var shape = system.shape;
        shape.enabled = false;

        var limit = system.limitVelocityOverLifetime;
        limit.enabled = true;
        limit.limit = 1000f;
        limit.drag = drag;

        var renderer = host.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;

        system.Play();
        return system;
    }

    private static void SetFade(ParticleSystem system, GradientColorKey[] colors, GradientAlphaKey[] alphas)
    {
        var gradient = new Gradient();
        gradient.SetKeys(colors, alphas);
        var color = system.colorOverLifetime;
        color.enabled = true;
        color.color = new ParticleSystem.MinMaxGradient(gradient);
    }
}
