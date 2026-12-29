using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Shared horizontal inventory bar displayed at the bottom of the screen during puzzle interactions.
/// Shows all items from the player's inventory with left/right scroll buttons.
/// Any puzzle controller implementing <see cref="IPuzzleDropHandler"/> can use this bar.
///
/// Uses a CanvasGroup to show/hide so the GameObject stays active and Awake/Start always run.
///
/// SETUP:
///   1. Create a child of Canvas with this component.
///   2. Assign slotPrefab (a GameObject with <see cref="PuzzleInventorySlot"/>).
///   3. Assign slotContent (Transform inside the viewport where slots are spawned).
///   4. Assign scrollLeftButton and scrollRightButton.
///   5. The viewport parent of slotContent should have a RectMask2D to clip hidden slots.
///   6. A CanvasGroup is added automatically — no need to set up manually.
/// </summary>
[RequireComponent(typeof(CanvasGroup))]
public class PuzzleInventoryBar : MonoBehaviour
{
    public static PuzzleInventoryBar Instance { get; private set; }

    /// <summary>True while the bar is currently shown for an active puzzle.</summary>
    public bool IsOpen => _isOpen;

    private const float DefaultGhostAlpha = 0.85f;

    [Header("References")]
    [Tooltip("Transform inside the masked viewport where slot instances are parented.")]
    [SerializeField] private RectTransform slotContent;

    [Tooltip("Prefab with PuzzleInventorySlot component, background Image, and child Icon Image.")]
    [SerializeField] private PuzzleInventorySlot slotPrefab;

    [Tooltip("Button that scrolls the bar one slot to the left.")]
    [SerializeField] private Button scrollLeftButton;

    [Tooltip("Button that scrolls the bar one slot to the right.")]
    [SerializeField] private Button scrollRightButton;

    [Header("Settings")]
    [Tooltip("Number of slots visible at once without scrolling.")]
    [SerializeField] private int visibleSlotCount = 5;

    [Tooltip("Shared error sounds for puzzles. Assigned once here — every puzzle plays through this set.")]
    [SerializeField] private ErrorSoundSet _errorSoundSet;

    [Tooltip("Width and height of each slot in pixels.")]
    [SerializeField] private float slotSize = 80f;

    [Tooltip("Horizontal spacing between slots in pixels.")]
    [SerializeField] private float slotSpacing = 8f;

    [Tooltip("Size of the drag ghost image in pixels.")]
    [SerializeField] private float ghostSize = 64f;

    [Tooltip("Bar height = slotSize + barVerticalPadding. " +
             "Increase this if taller slots overflow the bar.")]
    [SerializeField] private float barVerticalPadding = 30f;

    [Tooltip("Gap in pixels between the slot edge and the item icon on each side. " +
             "Set to 0 to fill the slot completely.")]
    [SerializeField] private float iconPadding = 4f;

    // ── Pool & state ─────────────────────────────────────────────────────────

    private PuzzleInventorySlot[] _slotPool;
    private int _activeSlotCount;
    private int _filledSlotCount; // slots that actually contain an item
    private int _scrollIndex;
    private IPuzzleDropHandler _activeHandler;
    private bool _isOpen;

    // ── Drag state ───────────────────────────────────────────────────────────

    /// <summary>True while the player is dragging an item from the inventory bar.</summary>
    public static bool IsDragging { get; private set; }

    /// <summary>The item currently being dragged, or null when not dragging.</summary>
    public static ItemData DraggedItem { get; private set; }

    /// <summary>
    /// Inventory slot index of the item currently being dragged.
    /// Set when drag begins; reset to -1 when drag ends.
    /// Read by puzzle drop handlers (e.g. ChemicalSynthesisController) to know
    /// which slot to return a result to.
    /// </summary>
    public static int DragSourceSlotIndex { get; private set; } = -1;

    private Image _dragGhost;
    private PuzzleInventorySlot _dragSource;
    private ItemData _dragItem;
    private bool _isDragging;
    private Canvas _rootCanvas;
    private CanvasGroup _canvasGroup;

    // Set by OnSlotDropReceived to signal that a slot-to-slot interaction occurred.
    // Actual execution (swap or craft) is deferred to OnSlotEndDrag so the device
    // drop can take priority when the cursor is also over a 3D device collider.
    private bool _droppedOnInventorySlot;
    private PuzzleInventorySlot _pendingSwapSource;
    private PuzzleInventorySlot _pendingSwapTarget;

    // Cached (barWidth - viewportWidth) / 2 — buttons + margins + gaps on one side.
    // Read once from the scene layout so the designer never needs to configure it manually.
    private float _buttonSideWidth;

    /// <summary>Width of one slot step used for scroll offset calculation.</summary>
    private float SlotStep => slotSize + slotSpacing;

    // ── Lifecycle ─────────────────────────────────────────────────────────────

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        _rootCanvas = GetComponentInParent<Canvas>()?.rootCanvas;
        _canvasGroup = GetComponent<CanvasGroup>();

        CacheButtonSideWidth();
        SetBarVisible(false);
    }

    private void Start()
    {
        ApplyLayout();
        CreateSlotPool();

        if (scrollLeftButton != null)
            scrollLeftButton.onClick.AddListener(ScrollLeft);

        if (scrollRightButton != null)
            scrollRightButton.onClick.AddListener(ScrollRight);
    }

    private void OnDestroy()
    {
        if (scrollLeftButton != null)
            scrollLeftButton.onClick.RemoveListener(ScrollLeft);

        if (scrollRightButton != null)
            scrollRightButton.onClick.RemoveListener(ScrollRight);

        UnsubscribeFromInventory();

        if (Instance == this)
            Instance = null;
    }

    // ── Public API ────────────────────────────────────────────────────────────

    /// <summary>
    /// Opens the bar and binds it to the given puzzle drop handler.
    /// All inventory items are displayed — no filtering.
    /// </summary>
    public void Show(IPuzzleDropHandler handler)
    {
        // Allow handler to be null if we just want to display the inventory without drop interaction.
        _activeHandler = handler;
        _scrollIndex = 0;
        _isOpen = true;

        SubscribeToInventory();
        RefreshSlots();
        SetBarVisible(true);
    }

    /// <summary>Hides the bar and disconnects from the current puzzle handler.</summary>
    public void Hide()
    {
        if (!_isOpen) return;

        _isOpen = false;
        _activeHandler = null;

        CancelDragIfActive();
        UnsubscribeFromInventory();
        ItemTooltip.Instance?.Hide();

        // Compact the inventory so items pack left with no gaps when the bar closes.
        InventorySystem.Instance?.Compact();

        SetBarVisible(false);
    }

    // ── Drag handlers (called by PuzzleInventorySlot) ─────────────────────────

    /// <summary>Begins a drag from the given slot — dims the source and spawns a ghost icon.</summary>
    public void OnSlotBeginDrag(PuzzleInventorySlot slot, PointerEventData eventData)
    {
        if (slot == null || !slot.HasItem) return;

        // Block new drags while the inspection/craft-preview window is open.
        if (ItemInspector.Instance != null && ItemInspector.Instance.IsInspecting) return;

        _dragSource = slot;
        _dragItem = slot.Item;
        _isDragging = true;
        IsDragging = true;
        DraggedItem = slot.Item;
        DragSourceSlotIndex = slot.SlotIndex;

        // Clear any stale state from a previous interaction.
        _droppedOnInventorySlot = false;
        _pendingSwapSource = null;
        _pendingSwapTarget = null;

        slot.SetDragVisual(dimmed: true);
        SpawnGhost(slot.Item.icon, eventData.position);
        UI.PuzzleCursor.Instance?.SetDragMode(true, _dragItem);
    }

    /// <summary>Moves the ghost to follow the cursor.</summary>
    public void OnSlotDrag(PointerEventData eventData)
    {
        if (_dragGhost != null)
            _dragGhost.rectTransform.position = eventData.position;
    }

    /// <summary>
    /// Ends the drag — tries the 3D device drop FIRST via the active handler.
    /// Only if the device does not accept the item does it fall back to executing
    /// the pending slot swap or craft recorded by OnSlotDropReceived.
    /// This order ensures device drops always win over accidental slot interactions,
    /// even when a slot's RectTransform overlaps the device area in screen space.
    /// </summary>
    public void OnSlotEndDrag(PuzzleInventorySlot slot, PointerEventData eventData)
    {
        if (!_isDragging)
            return;

        _isDragging = false;
        IsDragging = false;
        DraggedItem = null;
        UI.PuzzleCursor.Instance?.SetDragMode(false, null);
        DestroyGhost();

        // Block all drop interactions while the inspection/craft-preview window is open.
        if (ItemInspector.Instance != null && ItemInspector.Instance.IsInspecting)
        {
            slot?.SetDragVisual(dimmed: false);
            _dragSource = null;
            _dragItem = null;
            _droppedOnInventorySlot = false;
            _pendingSwapSource = null;
            _pendingSwapTarget = null;
            return;
        }

        // Capture source slot before any state is mutated.
        int sourceSlotIndex = _dragSource?.SlotIndex ?? -1;

        // ── 1. Try device drop first ──────────────────────────────────────────
        bool accepted = false;
        ItemData replacement = null;

        if (_dragItem != null && _activeHandler != null)
            accepted = _activeHandler.HandleDrop(_dragItem, eventData.position, out replacement);

        if (accepted)
        {
            // Device accepted — discard any pending slot interaction.
            _droppedOnInventorySlot = false;
            _pendingSwapSource = null;
            _pendingSwapTarget = null;

            // Guard: the inventory may have changed mid-drag (e.g. a device returned
            // an item and shifted slots). If the source slot no longer holds the
            // dragged item, fall back to reference-based removal — clearing by the
            // stale index would hit the wrong item (dupe or loss).
            if (replacement != null)
            {
                var inv = InventorySystem.Instance;
                if (inv != null)
                {
                    if (inv.GetItemAt(sourceSlotIndex) == _dragItem)
                        // Replace the SOURCE slot in place — never a scan-by-reference, which
                        // could hit a duplicate copy of the same ItemData in another slot and
                        // leave the dragged flask in the inventory while the device holds its liquid.
                        inv.ReplaceItemAt(sourceSlotIndex, replacement);
                    else
                    {
                        inv.RemoveItem(_dragItem);
                        inv.AddItem(replacement);
                    }
                }
            }
            else
            {
                var inv = InventorySystem.Instance;
                if (inv != null)
                {
                    if (inv.GetItemAt(sourceSlotIndex) == _dragItem)
                        // Clear the slot and compact so items pack left with no gaps.
                        inv.ClearSlot(sourceSlotIndex);
                    else
                        inv.RemoveItem(_dragItem);
                }
            }
            // RefreshSlots will be called by OnInventoryChanged event
        }
        // ── 2. Device didn't take it — execute pending slot swap/craft ────────
        else if (_droppedOnInventorySlot)
        {
            ExecutePendingSlotDrop();
            slot?.SetDragVisual(dimmed: false);
            _droppedOnInventorySlot = false;
            _pendingSwapSource = null;
            _pendingSwapTarget = null;
        }
        // ── 3. Nothing accepted the drop — restore item visual ─────────────────
        else
        {
            slot?.SetDragVisual(dimmed: false);

            if (_dragItem != null && _activeHandler != null && _errorSoundSet != null)
                AudioManager.Instance?.PlaySFX(_errorSoundSet.wrongItemSound, _errorSoundSet.wrongItemVolume);
        }

        DragSourceSlotIndex = -1;
        _dragSource = null;
        _dragItem = null;
    }

    /// <summary>
    /// Called by PuzzleInventorySlot.OnDrop when one slot is dropped on top of another.
    /// Only records the intention — does NOT execute yet.
    /// Execution is deferred to OnSlotEndDrag so the 3D device drop can take priority.
    /// </summary>
    public void OnSlotDropReceived(PuzzleInventorySlot targetSlot, PuzzleInventorySlot sourceSlot)
    {
        if (sourceSlot == null) return;

        // Block while the inspection/craft-preview window is open.
        if (ItemInspector.Instance != null && ItemInspector.Instance.IsInspecting) return;

        // Record the pending interaction — actual swap/craft happens in OnSlotEndDrag.
        _droppedOnInventorySlot = true;
        _pendingSwapSource = sourceSlot;
        _pendingSwapTarget = targetSlot;
    }

    /// <summary>
    /// Executes the slot-to-slot interaction recorded by OnSlotDropReceived.
    /// Tries crafting first; falls back to swapping positions (including into empty slots).
    /// </summary>
    private void ExecutePendingSlotDrop()
    {
        var source = _pendingSwapSource;
        var target = _pendingSwapTarget;
        if (source == null || target == null) return;

        // Try crafting only when both slots are occupied.
        if (target.HasItem && source.HasItem && InventorySystem.Instance != null &&
            InventorySystem.Instance.TryCombineDeferred(
                source.SlotIndex, target.SlotIndex, out ItemData craftResult))
        {
            ShowCraftResult(craftResult, source.SlotIndex);
            return;
        }

        // No recipe match → swap slot positions.
        // Works even when the target slot is empty — effectively moves the item.
        if (!InventorySystem.Instance.SwapSlots(source.SlotIndex, target.SlotIndex) && _errorSoundSet != null)
            AudioManager.Instance?.PlaySFX(_errorSoundSet.wrongItemSound, _errorSoundSet.wrongItemVolume);
    }

    /// <summary>
    /// Opens the ItemInspector preview for a freshly crafted item.
    /// The item is placed at <paramref name="originSlot"/> when the player confirms,
    /// then the inventory is compacted to close any gap left by the consumed ingredient.
    /// Falls back to AddItem when the inspector is unavailable or the item has no prefab.
    /// </summary>
    private void ShowCraftResult(ItemData result, int originSlot)
    {
        if (result == null) return;

        if (ItemInspector.Instance != null && result.inspectionPrefab != null)
        {
            ItemInspector.Instance.BeginInspection(result, null, item =>
            {
                PlaceCraftResult(item, originSlot);
            });
        }
        else
        {
            PlaceCraftResult(result, originSlot);
        }
    }

    /// <summary>
    /// Places the craft result at <paramref name="originSlot"/> (or first available slot as
    /// fallback via PlaceItemAt), then compacts the inventory to eliminate any remaining gaps.
    /// </summary>
    private void PlaceCraftResult(ItemData item, int originSlot)
    {
        var inv = InventorySystem.Instance;
        if (inv == null) return;

        if (originSlot >= 0)
            inv.PlaceItemAt(originSlot, item);
        else
            inv.AddItem(item);

        // Compact to close the hole left by the second consumed ingredient.
        inv.Compact();
    }

    // ── Scroll ────────────────────────────────────────────────────────────────

    private void ScrollLeft()
    {
        if (_scrollIndex <= 0) return;
        _scrollIndex--;
        UpdateContentPosition();
        UpdateButtonStates();
    }

    private void ScrollRight()
    {
        int maxIndex = Mathf.Max(0, _filledSlotCount - visibleSlotCount);
        if (_scrollIndex >= maxIndex) return;
        _scrollIndex++;
        UpdateContentPosition();
        UpdateButtonStates();
    }

    // ── Private ───────────────────────────────────────────────────────────────

    /// <summary>Creates the full slot pool based on InventorySystem.MaxSlots.</summary>
    private void CreateSlotPool()
    {
        int poolSize = InventorySystem.Instance != null
            ? InventorySystem.Instance.MaxSlots
            : visibleSlotCount;

        _slotPool = new PuzzleInventorySlot[poolSize];

        for (int i = 0; i < poolSize; i++)
        {
            var slot = Instantiate(slotPrefab, slotContent);

            // Apply slot size from the Inspector field — slotSize is the single source of truth.
            var slotRT = slot.GetComponent<RectTransform>();
            if (slotRT != null) slotRT.sizeDelta = new Vector2(slotSize, slotSize);

            slot.ApplyIconPadding(iconPadding);
            slot.Init(this);
            slot.SlotIndex = i;
            slot.Clear();
            slot.gameObject.SetActive(false);
            _slotPool[i] = slot;
        }
    }

    /// <summary>
    /// Mirrors the inventory into the slot pool 1-to-1.
    /// Every inventory slot is always visible: filled slots show the item icon,
    /// empty slots show only the slot background without an icon.
    /// </summary>
    private void RefreshSlots()
    {
        var inv = InventorySystem.Instance;
        if (inv == null || _slotPool == null) return;

        int slotCount = Mathf.Min(inv.MaxSlots, _slotPool.Length);

        int prevFilledCount = _filledSlotCount;
        int nowFilledCount = 0;
        for (int i = 0; i < slotCount; i++)
            if (inv.GetItemAt(i) != null) nowFilledCount++;

        // When a new item arrives, jump back to the start of the bar so the freshly
        // added item (always placed at slot 0) is immediately visible without scrolling.
        if (nowFilledCount > prevFilledCount)
            _scrollIndex = 0;

        for (int i = 0; i < slotCount; i++)
        {
            _slotPool[i].gameObject.SetActive(true);

            var item = inv.GetItemAt(i);
            if (item != null)
                _slotPool[i].SetItem(item);
            else
                _slotPool[i].Clear(); // background visible, icon hidden
        }

        _activeSlotCount = slotCount;
        _filledSlotCount = nowFilledCount;

        // Hide pool slots that exceed the inventory size (shouldn't happen in normal use).
        for (int i = slotCount; i < _slotPool.Length; i++)
        {
            _slotPool[i].Clear();
            _slotPool[i].gameObject.SetActive(false);
        }

        ClampScrollIndex();
        UpdateContentPosition();
        UpdateButtonStates();
    }

    private void ClampScrollIndex()
    {
        int maxIndex = Mathf.Max(0, _filledSlotCount - visibleSlotCount);
        _scrollIndex = Mathf.Clamp(_scrollIndex, 0, maxIndex);
    }

    /// <summary>Shifts the slot content so that _scrollIndex is the first visible slot.</summary>
    private void UpdateContentPosition()
    {
        if (slotContent == null) return;
        float targetX = -_scrollIndex * SlotStep;
        slotContent.anchoredPosition = new Vector2(targetX, slotContent.anchoredPosition.y);
    }

    private void UpdateButtonStates()
    {
        int maxIndex = Mathf.Max(0, _filledSlotCount - visibleSlotCount);

        if (scrollLeftButton != null)
            scrollLeftButton.interactable = _scrollIndex > 0;

        if (scrollRightButton != null)
            scrollRightButton.interactable = _scrollIndex < maxIndex;
    }

    // ── Layout ────────────────────────────────────────────────────────────────

    /// <summary>
    /// Caches the fixed side chrome (buttons + margins + gap) from the initial scene layout.
    /// Must be called in Awake before any resize happens.
    /// </summary>
    private void CacheButtonSideWidth()
    {
        var barRT      = GetComponent<RectTransform>();
        var viewportRT = slotContent != null ? slotContent.parent as RectTransform : null;

        if (barRT != null && viewportRT != null && viewportRT.sizeDelta.x > 0f)
            _buttonSideWidth = (barRT.sizeDelta.x - viewportRT.sizeDelta.x) * 0.5f;
        else
            _buttonSideWidth = 87f; // safe fallback matching the default scene setup
    }

    /// <summary>
    /// Resizes SlotViewport and the root bar RectTransform so that exactly
    /// <see cref="visibleSlotCount"/> slots fit without scrolling.
    /// Called automatically on Start and in the Editor via OnValidate — so changing
    /// <see cref="visibleSlotCount"/>, <see cref="slotSize"/>, or <see cref="slotSpacing"/>
    /// in the Inspector immediately updates the layout.
    /// </summary>
    private void ApplyLayout()
    {
        var barRT      = GetComponent<RectTransform>();
        var viewportRT = slotContent != null ? slotContent.parent as RectTransform : null;
        if (barRT == null || viewportRT == null) return;

        // In OnValidate _buttonSideWidth is not yet cached — recompute from current sizes.
        if (_buttonSideWidth == 0f)
            _buttonSideWidth = (barRT.sizeDelta.x - viewportRT.sizeDelta.x) * 0.5f;

        float viewportWidth = visibleSlotCount * slotSize +
                              Mathf.Max(0, visibleSlotCount - 1) * slotSpacing;

        viewportRT.sizeDelta = new Vector2(viewportWidth, viewportRT.sizeDelta.y);
        barRT.sizeDelta      = new Vector2(viewportWidth + _buttonSideWidth * 2f,
                                           slotSize + barVerticalPadding);

        // Keep HorizontalLayoutGroup spacing in sync with slotSpacing.
        var hlg = slotContent != null
            ? slotContent.GetComponent<HorizontalLayoutGroup>()
            : null;
        if (hlg != null)
            hlg.spacing = slotSpacing;
    }

    private void OnValidate()
    {
        ApplyLayout();

        // Update any already-instantiated slot instances immediately.
        // This makes Inspector changes take effect in Play Mode without restarting.
        if (slotContent == null) return;
        foreach (Transform child in slotContent)
        {
            var slotRT = child.GetComponent<RectTransform>();
            if (slotRT != null)
                slotRT.sizeDelta = new Vector2(slotSize, slotSize);

            var slot = child.GetComponent<PuzzleInventorySlot>();
            if (slot != null)
                slot.ApplyIconPadding(iconPadding);
        }
    }

    // ── Inventory subscription ────────────────────────────────────────────────

    private void SubscribeToInventory()
    {
        if (InventorySystem.Instance != null)
            InventorySystem.Instance.OnInventoryChanged += RefreshSlots;
    }

    private void UnsubscribeFromInventory()
    {
        if (InventorySystem.Instance != null)
            InventorySystem.Instance.OnInventoryChanged -= RefreshSlots;
    }

    // ── Ghost ─────────────────────────────────────────────────────────────────

    /// <summary>
    /// Searches the hovered UI elements for a PuzzleInventorySlot belonging to this bar,
    /// excluding the slot currently being dragged.
    /// </summary>
    private PuzzleInventorySlot FindHoveredBarSlot(PointerEventData eventData, PuzzleInventorySlot exclude)
    {
        foreach (var hoveredObj in eventData.hovered)
        {
            var slot = hoveredObj.GetComponent<PuzzleInventorySlot>();
            if (slot != null && slot != exclude && IsPoolSlot(slot))
                return slot;
        }
        return null;
    }

    private bool IsPoolSlot(PuzzleInventorySlot slot)
    {
        if (_slotPool == null) return false;
        foreach (var poolSlot in _slotPool)
            if (poolSlot == slot) return true;
        return false;
    }

    // ── Ghost ──────────────────────────────────────────────────────────────────

    private void SpawnGhost(Sprite sprite, Vector2 screenPos)
    {
        if (_rootCanvas == null || sprite == null) return;

        var go = new GameObject("PuzzleDragGhost", typeof(RectTransform));
        go.transform.SetParent(_rootCanvas.transform, false);

        // Override sorting so the ghost always renders above every other UI element
        // on the same canvas, regardless of hierarchy position.
        var overrideCanvas = go.AddComponent<Canvas>();
        overrideCanvas.overrideSorting = true;
        overrideCanvas.sortingOrder = _rootCanvas.sortingOrder + 100;

        var rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(ghostSize, ghostSize);
        rt.position = screenPos;

        _dragGhost = go.AddComponent<Image>();
        _dragGhost.sprite = sprite;
        _dragGhost.raycastTarget = false;
        _dragGhost.color = new Color(1f, 1f, 1f, DefaultGhostAlpha);
    }

    private void DestroyGhost()
    {
        if (_dragGhost != null)
        {
            Destroy(_dragGhost.gameObject);
            _dragGhost = null;
        }
    }

    /// <summary>Cancels any active drag — restores the source slot and destroys the ghost.</summary>
    private void CancelDragIfActive()
    {
        if (!_isDragging) return;
        _isDragging = false;
        IsDragging = false;
        DraggedItem = null;
        DragSourceSlotIndex = -1;
        _dragSource?.SetDragVisual(dimmed: false);
        DestroyGhost();
        UI.PuzzleCursor.Instance?.SetDragMode(false, null);
        _dragSource = null;
        _dragItem = null;
        _droppedOnInventorySlot = false;
        _pendingSwapSource = null;
        _pendingSwapTarget = null;
    }

    // ── Visibility ────────────────────────────────────────────────────────────

    /// <summary>
    /// Shows or hides the bar via CanvasGroup — the GameObject stays active
    /// so that Awake/Start always execute and Instance is always valid.
    /// </summary>
    private void SetBarVisible(bool visible)
    {
        if (_canvasGroup == null) return;

        _canvasGroup.alpha = visible ? 1f : 0f;
        _canvasGroup.interactable = visible;
        _canvasGroup.blocksRaycasts = visible;
    }
}
