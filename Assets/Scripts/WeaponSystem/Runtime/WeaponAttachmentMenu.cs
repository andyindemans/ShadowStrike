using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

// Attachment selection UI. While WeaponController has its customize session open, shows one
// selection area per allowed slot, placed on screen over that slot's AttachPoint_<Slot> child
// of the weapon root. Placeholder visuals, built entirely in code — no scene or prefab wiring.
public class WeaponAttachmentMenu : MonoBehaviour
{
    public const string AnchorPrefix = "AttachPoint_";

    private static readonly AttachmentSlot[] SlotOrder =
    {
        AttachmentSlot.Muzzle,
        AttachmentSlot.Barrel,
        AttachmentSlot.Scope,
        AttachmentSlot.Stock,
        AttachmentSlot.Grip,
    };

    private static readonly Color HeaderColor   = new Color(0.10f, 0.10f, 0.10f, 0.85f);
    private static readonly Color OptionColor   = new Color(0.18f, 0.18f, 0.18f, 0.90f);
    private static readonly Color EquippedColor = new Color(0.20f, 0.45f, 0.70f, 0.95f);

    //Refs #=======================#
    public WeaponController controller;

    //Config #=====================#
    public Vector2 areaSize = new Vector2(240f, 28f);
    public float optionHeight = 26f;
    public int fontSize = 15;

    //Runtime #====================#
    private readonly List<SlotArea> areas = new List<SlotArea>();
    private Canvas canvas;
    private RectTransform canvasRect;
    private Font font;
    private Weapon weapon;
    private SlotArea expandedArea;

    private sealed class Option
    {
        public AttachmentData attachment;
        public Image background;
    }

    private sealed class SlotArea
    {
        public AttachmentSlot slot;
        public Transform anchor;
        public RectTransform root;
        public Text header;
        public RectTransform optionList;
        public readonly List<Option> options = new List<Option>();
    }

    private void Awake()
    {
        if (controller == null) controller = GetComponentInParent<WeaponController>();

        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        BuildCanvas();
        for (int i = 0; i < SlotOrder.Length; i++) areas.Add(BuildArea(SlotOrder[i]));
        EnsureEventSystem();
    }

    private void OnEnable()
    {
        if (controller == null) return;
        controller.OnCustomizeOpened += Show;
        controller.OnCustomizeClosed += Hide;
    }

    private void OnDisable()
    {
        if (controller != null)
        {
            controller.OnCustomizeOpened -= Show;
            controller.OnCustomizeClosed -= Hide;
        }
        Hide();
    }

    private void OnDestroy()
    {
        if (canvas != null) Destroy(canvas.gameObject);
    }

    private void LateUpdate()
    {
        if (weapon == null) return;
        Camera viewCamera = controller != null ? controller.viewCamera : null;
        if (viewCamera == null) return;

        Rect bounds = canvasRect.rect;
        Vector2 halfSize = areaSize * 0.5f;

        for (int i = 0; i < areas.Count; i++)
        {
            SlotArea area = areas[i];
            if (area.anchor == null) continue;

            Vector3 screenPoint = viewCamera.WorldToScreenPoint(area.anchor.position);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screenPoint, null, out Vector2 local);
            local.x = Mathf.Clamp(local.x, bounds.xMin + halfSize.x, bounds.xMax - halfSize.x);
            local.y = Mathf.Clamp(local.y, bounds.yMin + halfSize.y, bounds.yMax - halfSize.y);
            area.root.anchoredPosition = local;
        }
    }

    //Session #====================#
    private void Show(Weapon shownWeapon)
    {
        Hide();

        weapon = shownWeapon;
        weapon.OnAttachmentChanged += HandleAttachmentChanged;
        expandedArea = null;

        for (int i = 0; i < areas.Count; i++)
        {
            SlotArea area = areas[i];
            area.anchor = FindAnchor(area.slot);
            area.root.gameObject.SetActive(area.anchor != null);
            if (area.anchor != null) BuildOptions(area);
        }

        Refresh();
        canvas.gameObject.SetActive(true);
    }

    private void Hide()
    {
        if (weapon != null) weapon.OnAttachmentChanged -= HandleAttachmentChanged;
        weapon = null;
        if (canvas != null) canvas.gameObject.SetActive(false);
    }

    private Transform FindAnchor(AttachmentSlot slot)
    {
        if (weapon.data == null || (weapon.data.allowedAttachmentSlots & slot) == 0) return null;

        Transform anchor = weapon.transform.Find(AnchorPrefix + slot);
        if (anchor == null)
        {
            Debug.LogWarning($"{weapon.name} allows {slot} attachments but has no {AnchorPrefix}{slot} child.", weapon);
        }
        return anchor;
    }

    private void HandleAttachmentChanged(AttachmentData changed)
    {
        Refresh();
    }

    private void ToggleArea(SlotArea area)
    {
        expandedArea = expandedArea == area ? null : area;
        if (expandedArea != null) expandedArea.root.SetAsLastSibling();
        Refresh();
    }

    private void Select(SlotArea area, AttachmentData attachment)
    {
        expandedArea = null;

        AttachmentData equipped = weapon.GetAttachment(area.slot);
        if (attachment != null) weapon.AddAttachment(attachment);
        else if (equipped != null) weapon.RemoveAttachment(equipped);

        Refresh();
    }

    private void Refresh()
    {
        for (int i = 0; i < areas.Count; i++)
        {
            SlotArea area = areas[i];
            if (area.anchor == null) continue;

            AttachmentData equipped = weapon.GetAttachment(area.slot);
            area.header.text = $"{LabelFor(area.slot)}: {DisplayName(equipped)}";
            area.optionList.gameObject.SetActive(area == expandedArea);

            for (int j = 0; j < area.options.Count; j++)
            {
                Option option = area.options[j];
                option.background.color = option.attachment == equipped ? EquippedColor : OptionColor;
            }
        }
    }

    private static string LabelFor(AttachmentSlot slot)
    {
        switch (slot)
        {
            case AttachmentSlot.Scope: return "Sights";
            case AttachmentSlot.Grip:  return "Undergrip";
            default:                   return slot.ToString();
        }
    }

    private static string DisplayName(AttachmentData attachment)
    {
        if (attachment == null) return "None";
        return string.IsNullOrEmpty(attachment.displayName) ? attachment.name : attachment.displayName;
    }

    //UI construction #============#
    private void BuildCanvas()
    {
        var canvasObject = new GameObject("AttachmentMenuCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        canvasRect = (RectTransform)canvasObject.transform;

        var scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        canvasObject.SetActive(false);
    }

    private static void EnsureEventSystem()
    {
        if (EventSystem.current != null) return;
        new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
    }

    private SlotArea BuildArea(AttachmentSlot slot)
    {
        var area = new SlotArea { slot = slot };
        area.root = CreateRect(slot + "Area", canvasRect, areaSize);

        Button header = CreateButton("Header", area.root, areaSize, HeaderColor, out area.header, out _);
        header.onClick.AddListener(() => ToggleArea(area));

        area.optionList = CreateRect("Options", area.root, areaSize);
        area.optionList.pivot = new Vector2(0.5f, 1f);
        area.optionList.anchoredPosition = new Vector2(0f, -areaSize.y * 0.5f);

        area.root.gameObject.SetActive(false);
        return area;
    }

    private void BuildOptions(SlotArea area)
    {
        for (int i = 0; i < area.options.Count; i++)
        {
            GameObject stale = area.options[i].background.gameObject;
            stale.SetActive(false);
            Destroy(stale);
        }
        area.options.Clear();

        AddOption(area, null);
        List<AttachmentData> available = weapon.data.availableAttachments;
        for (int i = 0; i < available.Count; i++)
        {
            if (available[i] != null && available[i].slot == area.slot) AddOption(area, available[i]);
        }

        area.optionList.sizeDelta = new Vector2(areaSize.x, area.options.Count * optionHeight);
    }

    private void AddOption(SlotArea area, AttachmentData attachment)
    {
        Button button = CreateButton("Option", area.optionList, new Vector2(areaSize.x, optionHeight), OptionColor, out Text label, out Image background);

        var rect = (RectTransform)button.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = new Vector2(0f, -area.options.Count * optionHeight);

        label.text = DisplayName(attachment);
        button.onClick.AddListener(() => Select(area, attachment));
        area.options.Add(new Option { attachment = attachment, background = background });
    }

    private Button CreateButton(string objectName, Transform parent, Vector2 size, Color color, out Text label, out Image background)
    {
        RectTransform rect = CreateRect(objectName, parent, size);
        background = rect.gameObject.AddComponent<Image>();
        background.color = color;

        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = background;

        RectTransform labelRect = CreateRect("Label", rect, size);
        label = labelRect.gameObject.AddComponent<Text>();
        label.font = font;
        label.fontSize = fontSize;
        label.alignment = TextAnchor.MiddleCenter;
        label.color = Color.white;
        label.raycastTarget = false;

        return button;
    }

    private static RectTransform CreateRect(string objectName, Transform parent, Vector2 size)
    {
        var rect = (RectTransform)new GameObject(objectName, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        return rect;
    }
}
