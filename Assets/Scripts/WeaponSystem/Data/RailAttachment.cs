using UnityEngine;

[CreateAssetMenu(fileName = "Rail", menuName = "ShadowStrike/Weapons/Attachments/Rail")]
public class RailAttachment : AttachmentData
{
    private void OnValidate()
    {
        slot = AttachmentSlot.Rails;
    }
}
