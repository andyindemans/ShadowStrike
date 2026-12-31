using UnityEngine;

[CreateAssetMenu(fileName = "Muzzle", menuName = "ShadowStrike/Weapons/Attachments/Muzzle")]
public class MuzzleAttachment : AttachmentData
{
    //Replaces the weapon's own muzzle flash while mounted
    public MuzzleFlash muzzleFlashPrefab;

    private void OnValidate()
    {
        slot = AttachmentSlot.Muzzle;
    }
}
