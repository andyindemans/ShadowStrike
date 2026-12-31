using UnityEngine;

// Magnified view for a scope model. While the weapon aims, a camera on the scope's line of sight
// renders into a texture that the Lens child's ScopeLens material shows magnified for the player's eye.
// The camera and texture are built in code; only the Lens child (a Quad, +z = line of sight) is authored.
// Runs after WeaponADSPose (50) so the FOV is sized from this frame's final eye position.
[DefaultExecutionOrder(60)]
public class ScopeOptic : MonoBehaviour
{
    public const string LensName = "Lens";

    private static readonly int ScopeTexId = Shader.PropertyToID("_ScopeTex");
    private static readonly int ScopeActiveId = Shader.PropertyToID("_ScopeActive");
    private static readonly int TanHalfFovId = Shader.PropertyToID("_TanHalfFov");
    private static readonly int MagnificationId = Shader.PropertyToID("_Magnification");
    private static readonly int ExitPupilDistanceId = Shader.PropertyToID("_ExitPupilDistance");

    //Refs #=======================#
    public Renderer lens;
    public Weapon weapon;
    public Camera viewCamera;

    //Config #=====================#
    public int textureSize = 1024;
    public float nearClip = 0.5f;           // skips the scope tube and the gun in front of the lens
    public float fieldMargin = 1.2f;        // extra scope-camera field beyond what the lens can show

    //Runtime #====================#
    private MaterialPropertyBlock properties;
    private RenderTexture view;
    private Camera scopeCamera;
    private Transform aimPoint;
    private ScopeAttachment scope;

    private void Awake()
    {
        if (lens == null)
        {
            Transform lensTransform = transform.Find(LensName);
            if (lensTransform != null) lens = lensTransform.GetComponent<Renderer>();
        }
        if (weapon == null) weapon = GetComponentInParent<Weapon>();
        if (viewCamera == null) viewCamera = GetComponentInParent<Camera>();
        if (viewCamera == null) viewCamera = Camera.main;
        aimPoint = transform.Find(WeaponAttachmentModels.ScopeAimPointName);
        properties = new MaterialPropertyBlock();
    }

    private void OnEnable()
    {
        if (weapon == null) return;
        weapon.OnAimIn += HandleAimIn;
        weapon.OnAimOut += HandleAimOut;
        scope = weapon.GetAttachment(AttachmentSlot.Scope) as ScopeAttachment;
        SetViewActive(weapon.IsAiming);
    }

    private void OnDisable()
    {
        if (weapon != null)
        {
            weapon.OnAimIn -= HandleAimIn;
            weapon.OnAimOut -= HandleAimOut;
        }
        SetViewActive(false);
    }

    private void OnDestroy()
    {
        if (view == null) return;
        view.Release();
        Destroy(view);
    }

    private void HandleAimIn()
    {
        SetViewActive(true);
    }

    private void HandleAimOut()
    {
        SetViewActive(false);
    }

    private void LateUpdate()
    {
        if (scopeCamera == null || !scopeCamera.enabled) return;

        Transform lensTransform = lens.transform;
        Vector3 eye = Quaternion.Inverse(lensTransform.rotation) * (viewCamera.transform.position - lensTransform.position);
        float eyeDistance = Mathf.Max(-eye.z, 0.02f);
        float lensRadius = lensTransform.lossyScale.x * 0.5f;
        float tanLensEdge = (lensRadius + new Vector2(eye.x, eye.y).magnitude) / eyeDistance;
        float tanHalfFov = tanLensEdge / scope.magnification * fieldMargin;
        scopeCamera.fieldOfView = 2f * Mathf.Atan(tanHalfFov) * Mathf.Rad2Deg;

        lens.GetPropertyBlock(properties);
        properties.SetFloat(TanHalfFovId, tanHalfFov);
        properties.SetFloat(MagnificationId, scope.magnification);
        properties.SetFloat(ExitPupilDistanceId, ExitPupilDistance(lensTransform));
        lens.SetPropertyBlock(properties);
    }

    private float ExitPupilDistance(Transform lensTransform)
    {
        if (aimPoint == null) return scope.eyeRelief;
        return Vector3.Dot(lensTransform.position - aimPoint.position, lensTransform.forward) + scope.eyeRelief;
    }

    private void SetViewActive(bool active)
    {
        active &= lens != null && viewCamera != null && scope != null && scope.magnification > 1f;
        if (active) EnsureScopeCamera();
        if (scopeCamera != null) scopeCamera.enabled = active;
        if (lens == null) return;

        lens.GetPropertyBlock(properties);
        properties.SetFloat(ScopeActiveId, active ? 1f : 0f);
        if (view != null) properties.SetTexture(ScopeTexId, view);
        lens.SetPropertyBlock(properties);
    }

    private void EnsureScopeCamera()
    {
        if (scopeCamera != null) return;

        view = new RenderTexture(textureSize, textureSize, 24, viewCamera.allowHDR ? RenderTextureFormat.DefaultHDR : RenderTextureFormat.Default)
        {
            name = name + "_View",
            antiAliasing = Mathf.Max(1, QualitySettings.antiAliasing),
        };

        var cameraObject = new GameObject("ScopeCamera");
        cameraObject.transform.SetParent(transform, false);
        scopeCamera = cameraObject.AddComponent<Camera>();
        scopeCamera.CopyFrom(viewCamera);
        cameraObject.transform.SetPositionAndRotation(lens.transform.position, lens.transform.rotation);
        scopeCamera.targetTexture = view;
        scopeCamera.nearClipPlane = nearClip;
        scopeCamera.cullingMask &= ~LayerMask.GetMask("TransparentFX");   // the muzzle flash would fill the picture
        scopeCamera.aspect = 1f;
        scopeCamera.depth = viewCamera.depth - 1f;
        scopeCamera.enabled = false;
    }
}
