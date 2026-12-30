using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

// Attachment selection UI. While WeaponController has its customize session open, shows one
// square box per allowed slot in a row above or below the weapon, each joined by a guide line
// to that slot's AttachPoint_<Slot> child of the weapon root. Clicking a box opens a grid of
// square option tiles. Every box and tile reserves a preview square for the attachment model.
// Rows and grids are placed by available screen space: they stack, wrap and clamp so nothing
// is drawn outside the screen margin.
// Placeholder visuals, built entirely in code — no scene or prefab wiring.
public class WeaponAttachmentMenu : MonoBehaviour
{
    public const string AnchorPrefix = "AttachPoint_";

    private const float OptionGap = 8f;
    private const float AnchorDotSize = 8f;

    //Row order is front-to-back on the gun, laid out left-to-right (the customize pose swings the muzzle left).
    private static readonly AttachmentSlot[] TopRow    = { AttachmentSlot.Muzzle, AttachmentSlot.Barrel, AttachmentSlot.Rails, AttachmentSlot.Scope };
    private static readonly AttachmentSlot[] BottomRow = { AttachmentSlot.Grip, AttachmentSlot.Stock };

    private static readonly Color BoxColor      = new Color(0.10f, 0.10f, 0.10f, 0.85f);
    private static readonly Color PreviewColor  = new Color(1.00f, 1.00f, 1.00f, 0.06f);
    private static readonly Color EquippedColor = new Color(0.20f, 0.45f, 0.70f, 0.95f);
    private static readonly Color LineColor     = new Color(1.00f, 1.00f, 1.00f, 0.80f);

    //Refs #=======================#
    public WeaponController controller;

    //Config (canvas units at 1920x1080) #=======#
    public float boxSize = 120f;
    public float boxGap = 36f;
    public float rowOffset = 210f;          // weapon centre to row centre
    public float layoutSlack = 12f;         // weapon drift the boxes ignore, so sway only moves the line ends
    public float screenMargin = 16f;
    public float lineThickness = 2f;
    public int optionsPerRow = 4;
    public int fontSize = 14;

    //Runtime #====================#
    private readonly List<SlotArea> areas = new List<SlotArea>();
    private Canvas canvas;
    private RectTransform canvasRect;
    private Font font;
    private Weapon weapon;
    private SlotArea expandedArea;
    private Vector2 layoutCentre;
    private bool snapLayout;
    private int rowsAbove;
    private int rowsBelow;

    private sealed class Tile
    {
        public RectTransform root;
        public Image background;
        public Button button;
        public Text title;
        public Text caption;
    }

    private sealed class Option
    {
        public AttachmentData attachment;
        public Tile tile;
    }

    private sealed class SlotArea
    {
        public AttachmentSlot slot;
        public bool prefersAbove;
        public int side;
        public Transform anchor;
        public Vector2 anchorPoint;
        public Vector2 boxPosition;
        public Tile box;
        public RectTransform line;
        public RectTransform dot;
        public RectTransform optionGrid;
        public readonly List<Option> options = new List<Option>();
    }

    private void Awake()
    {
        if (controller == null) controller = GetComponentInParent<WeaponController>();

        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        BuildCanvas();
        for (int i = 0; i < TopRow.Length; i++) areas.Add(BuildArea(TopRow[i], true));
        for (int i = 0; i < BottomRow.Length; i++) areas.Add(BuildArea(BottomRow[i], false));
        for (int i = 0; i < areas.Count; i++) areas[i].box.root.SetAsLastSibling();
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

        if (!ProjectAnchors(viewCamera, out Vector2 anchorCentre)) return;
        FollowLayoutCentre(anchorCentre);

        Rect bounds = SafeBounds();
        rowsAbove = 0;
        rowsBelow = 0;
        PlaceGroup(true, bounds);
        PlaceGroup(false, bounds);
        if (expandedArea != null) PlaceOptionGrid(expandedArea, bounds);
    }

    //Layout #=====================#
    private bool ProjectAnchors(Camera viewCamera, out Vector2 anchorCentre)
    {
        anchorCentre = Vector2.zero;
        int count = 0;

        for (int i = 0; i < areas.Count; i++)
        {
            SlotArea area = areas[i];
            if (area.anchor == null) continue;

            Vector3 screenPoint = viewCamera.WorldToScreenPoint(area.anchor.position);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screenPoint, null, out area.anchorPoint);
            anchorCentre += area.anchorPoint;
            count++;
        }

        if (count == 0) return false;
        anchorCentre /= count;
        return true;
    }

    private void FollowLayoutCentre(Vector2 anchorCentre)
    {
        if (snapLayout)
        {
            layoutCentre = anchorCentre;
            snapLayout = false;
            return;
        }

        Vector2 offset = anchorCentre - layoutCentre;
        float distance = offset.magnitude;
        if (distance > layoutSlack) layoutCentre += offset * (1f - layoutSlack / distance);
    }

    private Rect SafeBounds()
    {
        Rect rect = canvasRect.rect;
        return new Rect(rect.xMin + screenMargin, rect.yMin + screenMargin, rect.width - 2f * screenMargin, rect.height - 2f * screenMargin);
    }

    private void PlaceGroup(bool prefersAbove, Rect bounds)
    {
        int count = 0;
        for (int i = 0; i < areas.Count; i++)
        {
            if (areas[i].anchor != null && areas[i].prefersAbove == prefersAbove) count++;
        }
        if (count == 0) return;

        float half = boxSize * 0.5f;
        int boxesPerRow = Mathf.Max(1, Mathf.FloorToInt((bounds.width + boxGap) / (boxSize + boxGap)));
        int preferredSide = prefersAbove ? 1 : -1;

        for (int first = 0; first < count; first += boxesPerRow)
        {
            int side = ChooseSide(preferredSide, bounds);
            int level = side > 0 ? rowsAbove++ : rowsBelow++;
            float y = Mathf.Clamp(RowY(side, level), bounds.yMin + half, bounds.yMax - half);
            PlaceRow(prefersAbove, first, Mathf.Min(boxesPerRow, count - first), side, y, bounds);
        }
    }

    private int ChooseSide(int preferredSide, Rect bounds)
    {
        if (NextRowFits(preferredSide, bounds)) return preferredSide;
        if (NextRowFits(-preferredSide, bounds)) return -preferredSide;
        return preferredSide;
    }

    private bool NextRowFits(int side, Rect bounds)
    {
        float y = RowY(side, side > 0 ? rowsAbove : rowsBelow);
        float half = boxSize * 0.5f;
        return y - half >= bounds.yMin && y + half <= bounds.yMax;
    }

    private float RowY(int side, int level)
    {
        return layoutCentre.y + side * (rowOffset + level * (boxSize + boxGap));
    }

    private void PlaceRow(bool prefersAbove, int first, int boxesInRow, int side, float y, Rect bounds)
    {
        float half = boxSize * 0.5f;
        float step = boxSize + boxGap;
        float rowWidth = boxesInRow * step - boxGap;
        float x = ClampCentre(layoutCentre.x, rowWidth * 0.5f, bounds) - rowWidth * 0.5f + half;

        int indexInGroup = 0;
        for (int i = 0; i < areas.Count; i++)
        {
            SlotArea area = areas[i];
            if (area.anchor == null || area.prefersAbove != prefersAbove) continue;

            int index = indexInGroup++;
            if (index < first || index >= first + boxesInRow) continue;

            area.side = side;
            area.boxPosition = new Vector2(x, y);
            area.box.root.anchoredPosition = area.boxPosition;

            Vector2 edgeFacingWeapon = area.boxPosition + new Vector2(0f, -side * half);
            StretchLine(area.line, edgeFacingWeapon, area.anchorPoint);
            area.dot.anchoredPosition = area.anchorPoint;

            x += step;
        }
    }

    private void PlaceOptionGrid(SlotArea area, Rect bounds)
    {
        int count = area.options.Count;
        float step = boxSize + OptionGap;

        int columnsThatFit = Mathf.Max(1, Mathf.FloorToInt((bounds.width + OptionGap) / step));
        int columns = Mathf.Min(count, Mathf.Min(Mathf.Max(1, optionsPerRow), columnsThatFit));
        int rows = (count + columns - 1) / columns;
        if (rows * step - OptionGap > bounds.height)
        {
            columns = Mathf.Min(count, columnsThatFit);
            rows = (count + columns - 1) / columns;
        }
        var gridSize = new Vector2(columns * step - OptionGap, rows * step - OptionGap);

        float boxCentreToFarEdge = boxSize * 0.5f + OptionGap + gridSize.y;
        int direction = area.side;
        if (!GridFits(area, direction * boxCentreToFarEdge, bounds) && GridFits(area, -direction * boxCentreToFarEdge, bounds))
        {
            direction = -direction;
        }

        float halfHeight = gridSize.y * 0.5f;
        var gridCentre = new Vector2(
            ClampCentre(area.boxPosition.x, gridSize.x * 0.5f, bounds),
            Mathf.Clamp(area.boxPosition.y + direction * (boxCentreToFarEdge - halfHeight), bounds.yMin + halfHeight, bounds.yMax - halfHeight));

        area.optionGrid.sizeDelta = gridSize;
        area.optionGrid.anchoredPosition = gridCentre - area.boxPosition;

        for (int i = 0; i < count; i++)
        {
            float x = -gridSize.x * 0.5f + boxSize * 0.5f + (i % columns) * step;
            float fromEdgeNearBox = boxSize * 0.5f + (i / columns) * step;
            area.options[i].tile.root.anchoredPosition = new Vector2(x, direction * (fromEdgeNearBox - halfHeight));
        }
    }

    private static bool GridFits(SlotArea area, float offsetToFarEdge, Rect bounds)
    {
        float farEdge = area.boxPosition.y + offsetToFarEdge;
        return farEdge >= bounds.yMin && farEdge <= bounds.yMax;
    }

    private static float ClampCentre(float centre, float halfWidth, Rect bounds)
    {
        return Mathf.Clamp(centre, bounds.xMin + halfWidth, bounds.xMax - halfWidth);
    }

    private void StretchLine(RectTransform line, Vector2 from, Vector2 to)
    {
        Vector2 delta = to - from;
        line.anchoredPosition = (from + to) * 0.5f;
        line.sizeDelta = new Vector2(delta.magnitude, lineThickness);
        line.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
    }

    //Session #====================#
    private void Show(Weapon shownWeapon)
    {
        Hide();

        weapon = shownWeapon;
        weapon.OnAttachmentChanged += HandleAttachmentChanged;
        expandedArea = null;
        snapLayout = true;

        for (int i = 0; i < areas.Count; i++)
        {
            SlotArea area = areas[i];
            area.anchor = FindAnchor(area.slot);

            bool shown = area.anchor != null;
            area.box.root.gameObject.SetActive(shown);
            area.line.gameObject.SetActive(shown);
            area.dot.gameObject.SetActive(shown);
            if (shown) BuildOptions(area);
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
        if (expandedArea != null) expandedArea.box.root.SetAsLastSibling();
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
            area.box.caption.text = DisplayName(equipped);
            area.optionGrid.gameObject.SetActive(area == expandedArea);

            for (int j = 0; j < area.options.Count; j++)
            {
                Option option = area.options[j];
                option.tile.background.color = option.attachment == equipped ? EquippedColor : BoxColor;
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

    private SlotArea BuildArea(AttachmentSlot slot, bool prefersAbove)
    {
        var area = new SlotArea { slot = slot, prefersAbove = prefersAbove };

        area.line = CreateImage(slot + "Line", canvasRect, new Vector2(0f, lineThickness), LineColor).rectTransform;
        area.dot = CreateImage(slot + "Dot", canvasRect, new Vector2(AnchorDotSize, AnchorDotSize), LineColor).rectTransform;

        area.box = BuildTile(slot + "Box", canvasRect);
        area.box.title.text = LabelFor(slot);
        area.box.button.onClick.AddListener(() => ToggleArea(area));

        area.optionGrid = CreateRect("Options", area.box.root, Vector2.zero);

        area.box.root.gameObject.SetActive(false);
        area.line.gameObject.SetActive(false);
        area.dot.gameObject.SetActive(false);
        return area;
    }

    private void BuildOptions(SlotArea area)
    {
        for (int i = 0; i < area.options.Count; i++)
        {
            GameObject stale = area.options[i].tile.root.gameObject;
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
    }

    private void AddOption(SlotArea area, AttachmentData attachment)
    {
        Tile tile = BuildTile("Option", area.optionGrid);
        tile.caption.text = DisplayName(attachment);
        tile.button.onClick.AddListener(() => Select(area, attachment));
        area.options.Add(new Option { attachment = attachment, tile = tile });
    }

    private Tile BuildTile(string objectName, Transform parent)
    {
        float titleHeight = boxSize * 0.2f;
        float previewSize = boxSize * 0.5f;
        float captionHeight = boxSize * 0.25f;
        float padding = (boxSize - titleHeight - previewSize - captionHeight) * 0.25f;
        float textWidth = boxSize - 8f;

        float titleY = boxSize * 0.5f - padding - titleHeight * 0.5f;
        float previewY = titleY - titleHeight * 0.5f - padding - previewSize * 0.5f;
        float captionY = -boxSize * 0.5f + padding + captionHeight * 0.5f;

        var tile = new Tile();
        tile.background = CreateImage(objectName, parent, new Vector2(boxSize, boxSize), BoxColor);
        tile.background.raycastTarget = true;
        tile.root = tile.background.rectTransform;
        tile.button = tile.root.gameObject.AddComponent<Button>();
        tile.button.targetGraphic = tile.background;

        Image preview = CreateImage("Preview", tile.root, new Vector2(previewSize, previewSize), PreviewColor);
        preview.rectTransform.anchoredPosition = new Vector2(0f, previewY);

        tile.title = CreateText("Title", tile.root, new Vector2(textWidth, titleHeight), titleY);
        tile.caption = CreateText("Caption", tile.root, new Vector2(textWidth, captionHeight), captionY);
        tile.caption.resizeTextForBestFit = true;
        tile.caption.resizeTextMinSize = 8;
        tile.caption.resizeTextMaxSize = fontSize;
        return tile;
    }

    private Text CreateText(string objectName, Transform parent, Vector2 size, float y)
    {
        RectTransform rect = CreateRect(objectName, parent, size);
        rect.anchoredPosition = new Vector2(0f, y);

        Text text = rect.gameObject.AddComponent<Text>();
        text.font = font;
        text.fontSize = fontSize;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = Color.white;
        text.raycastTarget = false;
        return text;
    }

    private static Image CreateImage(string objectName, Transform parent, Vector2 size, Color color)
    {
        Image image = CreateRect(objectName, parent, size).gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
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
