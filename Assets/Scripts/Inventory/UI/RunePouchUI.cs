using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Controls the rune pouch icon visibility and hover tooltip.
/// The pouch appears in the inventory panel once at least one rune has been collected.
/// Hovering shows collected / remaining rune counts via <see cref="ItemTooltip"/>.
/// </summary>
public class RunePouchUI : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    public static RunePouchUI Instance { get; private set; }

    // Tooltip title uses a localization key with the original string as fallback.

    [Header("Icons")]
    [Tooltip("Sprite shown while runes are still being collected.")]
    [SerializeField] private Sprite pouchIcon;

    private RectTransform _rectTransform;
    private Image _image;

    private void Awake()
    {
        Instance = this;
        _rectTransform = GetComponent<RectTransform>();
        _image = GetComponent<Image>();

        if (InventorySystem.Instance == null)
        {
            Debug.LogError("[RunePouchUI] InventorySystem не найден в сцене!", this);
            return;
        }

        InventorySystem.Instance.OnRunesChanged += UpdateVisibility;
        InventorySystem.Instance.OnInventoryChanged += UpdateVisibility;
        UpdateVisibility();
    }

    private void OnDestroy()
    {
        if (InventorySystem.Instance != null)
        {
            InventorySystem.Instance.OnRunesChanged -= UpdateVisibility;
            InventorySystem.Instance.OnInventoryChanged -= UpdateVisibility;
        }
    }

    /// <summary>Shows the pouch when at least one rune has been collected.</summary>
    private void UpdateVisibility()
    {
        if (InventorySystem.Instance == null) return;

        int collected = InventorySystem.Instance.CollectedRuneCount;

        if (collected <= 0)
        {
            gameObject.SetActive(false);
            return;
        }

        gameObject.SetActive(true);

        if (_image != null)
            _image.sprite = pouchIcon;
    }

    /// <summary>Shows the localized rune pouch tooltip with progress on pointer entry.</summary>
    public void OnPointerEnter(PointerEventData eventData)
    {
        if (InventorySystem.Instance == null) return;

        string title = Localization.Get(LocalizationKeys.TooltipRunePouch);
        int collected = InventorySystem.Instance.CollectedRuneCount;
        int total = InventorySystem.Instance.TotalRuneCount;
        string description = $"Собрано: {collected} / {total}";

        ItemTooltip.Instance?.Show(title, description, eventData.position);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        ItemTooltip.Instance?.Hide();
    }
}
