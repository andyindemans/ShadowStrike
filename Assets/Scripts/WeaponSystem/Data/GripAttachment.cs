using UnityEngine;

[CreateAssetMenu(fileName = "Grip", menuName = "ShadowStrike/Weapons/Attachments/Grip")]
public class GripAttachment : AttachmentData
{
    private void OnValidate()
    {
        slot = AttachmentSlot.Grip;
    }
}
