using System;
using UnityEngine;
using UnityEngine.InputSystem;

// The prop that starts the waves: press Interact while standing at it and looking at it.
// Owns the cap's local position (it stays pressed in once the waves run).
public class WaveStartButton : MonoBehaviour
{
    //Refs #=======================#
    public WaveManager waves;
    public Movement movement;
    public Transform cap;

    //Config #=====================#
    public float reach = 2.5f;                       // m from the view camera to the cap
    public float maxLookAngle = 40f;                 // degrees between the view direction and the cap
    public float pressDepth = 0.03f;
    public float pressSpeed = 18f;

    //Events #=====================#
    public event Action<bool> OnFocusChanged;        // true while a press would start the waves

    //Runtime #====================#
    private InputAction interact;
    private Transform view;
    private Vector3 capRestPosition;
    private bool focused;
    private bool pressed;

    private void Awake()
    {
        if (waves == null) waves = GetComponentInParent<WaveManager>();
        if (movement == null) movement = FindAnyObjectByType<Movement>();
        if (cap != null) capRestPosition = cap.localPosition;
    }

    private void Start()
    {
        if (movement == null) return;

        view = movement.camera != null ? movement.camera.transform : movement.playerCam;
        interact = movement.InputSystem.Movement.Interact;
        interact.performed += OnInteract;
    }

    private void OnDestroy()
    {
        if (interact != null) interact.performed -= OnInteract;
    }

    private void Update()
    {
        SetFocused(CanPress());

        if (cap == null) return;
        Vector3 target = capRestPosition + Vector3.down * (pressed ? pressDepth : 0f);
        cap.localPosition = Vector3.Lerp(target, cap.localPosition, Mathf.Exp(-pressSpeed * Time.deltaTime));
    }

    private bool CanPress()
    {
        if (pressed || waves == null || view == null || cap == null) return false;

        Vector3 toCap = cap.position - view.position;
        return toCap.sqrMagnitude <= reach * reach && Vector3.Angle(view.forward, toCap) <= maxLookAngle;
    }

    private void OnInteract(InputAction.CallbackContext context)
    {
        if (!focused || !waves.StartWaves()) return;

        pressed = true;
        SetFocused(false);
    }

    private void SetFocused(bool value)
    {
        if (focused == value) return;
        focused = value;
        OnFocusChanged?.Invoke(focused);
    }
}
