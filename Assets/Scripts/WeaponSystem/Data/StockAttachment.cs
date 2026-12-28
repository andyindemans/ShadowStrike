using UnityEngine;

[CreateAssetMenu(fileName = "Stock", menuName = "ShadowStrike/Weapons/Attachments/Stock")]
public class StockAttachment : AttachmentData
{
    private void OnValidate()
    {
        slot = AttachmentSlot.Stock;
    }
}
