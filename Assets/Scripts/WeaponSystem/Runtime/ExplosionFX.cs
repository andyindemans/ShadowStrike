using UnityEngine;

// Scene-wide host for explosion visuals: a fireball, smoke and sparks (particle systems built in code and fed with
// Emit) plus a point light flash. Created by the first explosion with that explosive's materials.
public class ExplosionFX : MonoBehaviour
{
    private static ExplosionFX instance;

    //Config #=====================#
    public Color flashColor = new Color(1f, 0.72f, 0.4f);
    public float flashIntensity = 6f;
    public float flashRange = 10f;
    public float flashDuration = 0.25f;              // s
    public int fireballCount = 14;
    public int smokeCount = 18;
    public int sparkCount = 30;

    //Runtime #====================#
    private ParticleSystem fireball;
    private ParticleSystem smoke;
    private ParticleSystem sparks;
    private Light flash;
    private float flashClock = -1f;

    public static ExplosionFX For(Material fireMaterial, Material smokeMaterial)
    {
        if (instance == null)
        {
            instance = new GameObject("ExplosionFX").AddComponent<ExplosionFX>();
            instance.Build(fireMaterial, smokeMaterial);
        }
        return instance;
    }

    private void Build(Material fireMaterial, Material smokeMaterial)
    {
        fireball = CreateParticles("Fireball", fireMaterial, -0.1f, 6f);
        SetFade(fireball, new[]
        {
            new GradientColorKey(new Color(1f, 0.95f, 0.8f), 0f),
            new GradientColorKey(new Color(1f, 0.5f, 0.15f), 0.3f),
            new GradientColorKey(new Color(0.4f, 0.08f, 0.02f), 0.7f),
        }, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.5f), new GradientAlphaKey(0f, 1f) });
        Grow(fireball, 0.5f);

        smoke = CreateParticles("Smoke", smokeMaterial, -0.06f, 2.5f);
        SetFade(smoke, new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.05f), new GradientAlphaKey(0.7f, 0.5f), new GradientAlphaKey(0f, 1f) });
        Grow(smoke, 0.5f);
        var noise = smoke.noise;
        noise.enabled = true;
        noise.strength = 0.4f;
        noise.frequency = 0.4f;
        noise.scrollSpeed = 0.25f;
        noise.damping = true;

        sparks = CreateParticles("Sparks", fireMaterial, 1f, 0.8f);
        SetFade(sparks, new[] { new GradientColorKey(new Color(1f, 0.85f, 0.5f), 0f), new GradientColorKey(new Color(1f, 0.45f, 0.1f), 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
        var sparkRenderer = sparks.GetComponent<ParticleSystemRenderer>();
        sparkRenderer.renderMode = ParticleSystemRenderMode.Stretch;
        sparkRenderer.velocityScale = 0.04f;
        sparkRenderer.lengthScale = 1.5f;

        flash = new GameObject("Flash").AddComponent<Light>();
        flash.transform.SetParent(transform, false);
        flash.type = LightType.Point;
        flash.color = flashColor;
        flash.range = flashRange;
        flash.shadows = LightShadows.None;
        flash.enabled = false;
    }

    private void Update()
    {
        if (flashClock < 0f) return;

        flashClock += Time.deltaTime;
        float t = flashClock / Mathf.Max(flashDuration, 1e-4f);
        if (t >= 1f)
        {
            flash.enabled = false;
            flashClock = -1f;
            return;
        }
        flash.intensity = flashIntensity * (1f - t) * (1f - t);
    }

    public void Play(Vector3 position, Vector3 up)
    {
        var emit = new ParticleSystem.EmitParams();

        for (int i = 0; i < fireballCount; i++)
        {
            emit.position = position + Random.insideUnitSphere * 0.1f;
            emit.velocity = Heading(up, 0.8f) * Random.Range(2f, 6f);
            emit.startSize = Random.Range(0.5f, 1.1f);
            emit.startLifetime = Random.Range(0.25f, 0.5f);
            emit.startColor = Color.white;
            emit.rotation = Random.Range(0f, 360f);
            emit.angularVelocity = Random.Range(-90f, 90f);
            fireball.Emit(emit, 1);
        }

        for (int i = 0; i < smokeCount; i++)
        {
            emit.position = position + Random.insideUnitSphere * 0.2f;
            emit.velocity = Heading(up, 1f) * Random.Range(1f, 4f);
            emit.startSize = Random.Range(0.7f, 1.4f);
            emit.startLifetime = Random.Range(2.5f, 5f);
            emit.startColor = new Color(0.2f, 0.19f, 0.18f, 0.85f);
            emit.rotation = Random.Range(0f, 360f);
            emit.angularVelocity = Random.Range(-30f, 30f);
            smoke.Emit(emit, 1);
        }

        for (int i = 0; i < sparkCount; i++)
        {
            emit.position = position;
            emit.velocity = Heading(up, 1.3f) * Random.Range(6f, 15f);
            emit.startSize = Random.Range(0.015f, 0.03f);
            emit.startLifetime = Random.Range(0.4f, 1f);
            emit.startColor = Color.white;
            emit.rotation = 0f;
            emit.angularVelocity = 0f;
            sparks.Emit(emit, 1);
        }

        flash.transform.position = position + up * 0.3f;
        flash.intensity = flashIntensity;
        flash.enabled = true;
        flashClock = 0f;
    }

    // A random direction leaning toward up; spread 0 is straight up, larger values approach a full sphere
    private static Vector3 Heading(Vector3 up, float spread)
    {
        return (up + Random.insideUnitSphere * spread * 1.5f).normalized;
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
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.sortMode = ParticleSystemSortMode.Distance;
        renderer.maxParticleSize = 3f;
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

    private static void Grow(ParticleSystem system, float startScale)
    {
        var size = system.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, startScale, 1f, 1f));
    }
}
