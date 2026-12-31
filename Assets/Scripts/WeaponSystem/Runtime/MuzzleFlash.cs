using UnityEngine;

// A weapon's muzzle flash: flame cards with a random variant, roll and size per shot, a light and a puff of smoke.
// Lives on layer TransparentFX, which magnified scopes leave out of their picture.
public class MuzzleFlash : MonoBehaviour
{
    private const int VariantCount = 4;     // columns in the flame atlas

    private static readonly int VariantId = Shader.PropertyToID("_Variant");
    private static readonly int AgeId = Shader.PropertyToID("_Age");

    //Refs #=======================#
    public Renderer flame;
    public Light flashLight;
    public ParticleSystem smoke;

    //Config #=====================#
    public float duration = 0.05f;          // s; a shot is drawn for at least one frame
    public float sizeJitter = 0.2f;
    public int smokePuffs = 1;

    //Runtime #====================#
    private MaterialPropertyBlock properties;
    private float lightIntensity;
    private float startTime;

    private void Awake()
    {
        properties = new MaterialPropertyBlock();
        lightIntensity = flashLight.intensity;
        SetVisible(false);
    }

    private void OnDisable()
    {
        SetVisible(false);
    }

    public void Play(float scale)
    {
        startTime = Time.time;

        Transform cards = flame.transform;
        cards.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
        cards.localScale = Vector3.one * (scale * Random.Range(1f - sizeJitter, 1f + sizeJitter));
        properties.SetFloat(VariantId, Random.Range(0, VariantCount));

        SetVisible(true);
        ShowAge(0f);
        smoke.Emit(smokePuffs);
    }

    private void LateUpdate()
    {
        if (!flame.enabled) return;

        float age = (Time.time - startTime) / Mathf.Max(duration, 1e-4f);
        if (age >= 1f) SetVisible(false);
        else ShowAge(age);
    }

    private void ShowAge(float age)
    {
        properties.SetFloat(AgeId, age);
        flame.SetPropertyBlock(properties);
        flashLight.intensity = lightIntensity * (1f - age) * (1f - age);
    }

    private void SetVisible(bool visible)
    {
        flame.enabled = visible;
        flashLight.enabled = visible;
    }
}
