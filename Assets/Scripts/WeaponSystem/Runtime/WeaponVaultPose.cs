using UnityEngine;

// Lifts and cants the gun in the right hand while the left hand is planted for a vault.
//
// VaultRig sits between SlideRig and CustomizeRig so this composes with the other pose drivers
// — each transform has a single writer.
public class WeaponVaultPose : MonoBehaviour
{
    //Refs #=======================#
    public VaultHand vaultHand;
    public Transform vaultRig;

    //Config #=====================#
    public Vector3 positionOffset = new Vector3(0.02f, 0.12f, -0.04f);   // m
    public Vector3 rotationOffset = new Vector3(-14f, 6f, -24f);         // degrees; -z cants the gun's top to the right
    public Vector3 tiltPivot = new Vector3(0.15f, -0.2f, 0.45f);         // roughly the grip
    public float lerpSpeed = 16f;                                        // 1/s

    //Runtime #====================#
    private Vector3 restPos;
    private Quaternion restRot;
    private bool restCached;
    private float weight;

    private void Awake()
    {
        if (vaultHand == null) vaultHand = GetComponent<VaultHand>();
    }

    private void Start()
    {
        if (vaultRig == null) return;
        restPos = vaultRig.localPosition;
        restRot = vaultRig.localRotation;
        restCached = true;
    }

    private void Update()
    {
        if (!restCached || vaultHand == null) return;

        weight = Mathf.Lerp(weight, vaultHand.LeftHandWeight, 1f - Mathf.Exp(-lerpSpeed * Time.deltaTime));
        Quaternion tilt = Quaternion.Euler(rotationOffset * weight);
        Vector3 pivotCompensation = tiltPivot - tilt * tiltPivot;
        vaultRig.localPosition = restPos + restRot * (positionOffset * weight + pivotCompensation);
        vaultRig.localRotation = restRot * tilt;
    }
}
