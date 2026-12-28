using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Singleton. Shows a 3D inspection view of a world item before adding it to inventory.
/// Uses a dedicated camera rendering to a runtime RenderTexture displayed via RawImage.
/// Left mouse drag rotates the item. Click to take, Escape to cancel.
/// </summary>
public class ItemInspector : MonoBehaviour
{
    public static ItemInspector Instance { get; private set; }

    /// <summary>True while any inspection or preview panel is open.</summary>
    public bool IsInspecting => _isInspecting;

    /// <summary>
    /// True when the panel currently holds a deferred result that exists nowhere else —
    /// a crafted item or device output whose pickup callback returns it to the inventory.
    /// While true, closing the panel must confirm (not cancel), and the puzzle must not exit.
    /// </summary>
    public bool HoldsDeferredResult => _isInspecting && _onPickup != null && _worldObject == null;

    [Header("Camera")]
    [SerializeField] private Camera inspectionCamera;

    [Header("UI")]
    [SerializeField] private GameObject inspectionPanel;
    [SerializeField] private RawImage previewImage;
    [SerializeField] private TextMeshProUGUI itemNameText;
    [SerializeField] private TextMeshProUGUI descriptionText;

    [Header("Rotation")]
    [Tooltip("Degrees of rotation per pixel of mouse movement (same model as InventoryItemPreview).")]
    [SerializeField] private float dragRotationDegreesPerPixel = 0.5f;
    [Tooltip("Initial euler rotation applied to the model when inspection opens. Gives a 3/4 perspective look by default.")]
    [SerializeField] private Vector3 initialRotation = new Vector3(15f, -35f, 0f);

    [Header("Scale-In Animation")]
    [Tooltip("Duration of the scale-in animation when inspection opens (seconds).")]
    [SerializeField] private float scaleInDuration = 0.45f;

    [Header("Idle Spin")]
    [Tooltip("Continuous rotation speed while the player is not dragging (degrees/sec).")]
    [SerializeField] private float idleSpinSpeed = 40f;

    /// <summary>Idle spin speed for the current item, honoring the per-item multiplier from ItemData.</summary>
    private float EffectiveIdleSpinSpeed =>
        _currentItem != null ? idleSpinSpeed * _currentItem.previewSpinSpeedMultiplier : idleSpinSpeed;

    [Header("Settings")]
    [SerializeField] private string inspectionLayerName = "Inspection";
    [Tooltip("Multiplier for camera distance from model. Higher = model appears smaller.")]
    [SerializeField] private float framingMultiplier = 2.2f;

    [Header("Audio")]
    [SerializeField] private AudioClip pickupClip;

    private static readonly Vector3 InspectionOrigin = new Vector3(0f, -1000f, 0f);
    private const float InspectionDistance = 1.5f;

    private RenderTexture _renderTexture;
    private int _inspectionLayer;
    private ItemData _currentItem;
    private GameObject _worldObject;
    private System.Action<ItemData> _onPickup;
    private GameObject _inspectionInstance;
    private GameObject _inspectionPivot;
    private GameObject _inspectionLight;
    private GameObject _inspectionLightRim;
    private GameObject _inspectionProbe;
    private bool _isInspecting;
private bool _ignoreInputThisFrame;
    private float _scaleInTimer;

    // True when the panel is open as a read-only preview from the inventory (no pickup).
    private bool _isPreviewMode;

    // True when the panel is open for an inspect-only world object — shows name and description
    // but never adds to inventory or destroys the world object.
    private bool _isInspectOnly;

    private const float DragThresholdPx = 25f;
    private Vector2 _mouseDownPos;
    private bool _mouseWasDragged;

    // True when inspection was opened while LMB was already held (e.g. LMB pickup).
    // Prevents the held click from immediately cancelling the idle spin or confirming pickup.
    private bool _waitForMouseRelease;

    private void Awake()
    {
        Instance = this;

        try
        {
            _inspectionLayer = LayerMask.NameToLayer(inspectionLayerName);
            if (_inspectionLayer == -1)
                Debug.LogError($"ItemInspector: Layer '{inspectionLayerName}' not found.", this);

            // Fixed RT — camera aspect matches the RT aspect regardless of screen resolution.
            // 3:2 format (1536×1024) gives a wider preview frame.
            // PreviewImage must have an AspectRatioFitter (FitInParent, ratio=1.5) to display correctly.
            _renderTexture = new RenderTexture(1536, 1024, 16);
            _renderTexture.Create();

            if (inspectionCamera != null)
            {
                inspectionCamera.allowHDR        = false;
                inspectionCamera.orthographic    = true;
                inspectionCamera.aspect          = 1.5f; // 3:2 — matches the 1536×1024 RenderTexture
                inspectionCamera.clearFlags      = CameraClearFlags.SolidColor;
                inspectionCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);
                inspectionCamera.targetTexture   = _renderTexture;
                inspectionCamera.cullingMask     = _inspectionLayer != -1 ? 1 << _inspectionLayer : 0;
            }

            if (previewImage != null)
                previewImage.texture = _renderTexture;
        }
        catch (System.Exception e)
        {
            Debug.LogError($"[ItemInspector] Awake exception: {e}", this);
        }
    }

    private void Start()
    {
    }

    private void Update()
    {
        if (!_isInspecting || _inspectionPivot == null) return;

        // Always track LMB press first — before any early returns — so _mouseDownPos
        // is never missed when the press coincides with _ignoreInputThisFrame or
        // _waitForMouseRelease clearing in the same frame.
        if (Mouse.current.leftButton.wasPressedThisFrame)
        {
            _mouseDownPos    = Mouse.current.position.ReadValue();
            _mouseWasDragged = false;
        }

        // Пропускаем первый кадр — та же кнопка открыла инспекцию
        if (_ignoreInputThisFrame)
        {
            _ignoreInputThisFrame = false;
            return;
        }

        // If inspection was opened while LMB was held, wait until the player releases it.
        // This prevents the lingering click from cancelling the idle spin or confirming pickup.
        if (_waitForMouseRelease)
        {
            if (Mouse.current.leftButton.isPressed)
                return;

            // LMB just released this frame — clear the flag but skip this frame entirely
            // so wasReleasedThisFrame doesn't immediately trigger ConfirmPickup.
            _waitForMouseRelease = false;
            return;
        }

        bool userDragging = Mouse.current.leftButton.isPressed;

        // Scale-in: ease-out cubic from 0 → 1 over scaleInDuration.
        if (_scaleInTimer > 0f)
        {
            float t     = 1f - (_scaleInTimer / scaleInDuration);
            float eased = 1f - Mathf.Pow(1f - t, 3f);
            _inspectionPivot.transform.localScale = Vector3.one * eased;
            _scaleInTimer -= Time.deltaTime;

            if (_scaleInTimer <= 0f)
                _inspectionPivot.transform.localScale = Vector3.one;
        }

        if (userDragging && (Mouse.current.position.ReadValue() - _mouseDownPos).magnitude > DragThresholdPx)
            _mouseWasDragged = true;

        if (_isPreviewMode || _isInspectOnly)
        {
            // In preview mode: rotation only, close on LMB click / RMB / Escape / E.
            if (userDragging)
            {
                Vector2 delta = Mouse.current.delta.ReadValue();
                if (_currentItem == null || !_currentItem.lockRotationY)
                    _inspectionPivot.transform.Rotate(Vector3.up,    -delta.x * dragRotationDegreesPerPixel, Space.World);
                if (_currentItem == null || !_currentItem.lockRotationX)
                    _inspectionPivot.transform.Rotate(Vector3.right,  delta.y * dragRotationDegreesPerPixel, Space.World);
            }
            else if (_currentItem == null || (!_currentItem.disableIdleSpin && !_currentItem.lockRotationY))
            {
                _inspectionPivot.transform.Rotate(Vector3.up, EffectiveIdleSpinSpeed * Time.deltaTime, Space.World);
            }

            if (Mouse.current.leftButton.wasReleasedThisFrame && !_mouseWasDragged)
            {
                EndInspection();
                return;
            }

            if (Keyboard.current.escapeKey.wasPressedThisFrame ||
                Mouse.current.rightButton.wasPressedThisFrame)
            {
                EndInspection();
            }
            return;
        }

        // LMB release without significant mouse movement = pick up.
        // Holding LMB and dragging the mouse rotates the model; releasing after
        // a drag is intentionally ignored so the item doesn't vanish mid-rotation.
        if (Mouse.current.leftButton.wasReleasedThisFrame && !_mouseWasDragged)
        {
            ConfirmPickup();
            return;
        }

        if (userDragging)
        {
            // Manual rotation while dragging.
            Vector2 delta = Mouse.current.delta.ReadValue();
            if (_currentItem == null || !_currentItem.lockRotationY)
                _inspectionPivot.transform.Rotate(Vector3.up,    -delta.x * dragRotationDegreesPerPixel, Space.World);
            if (_currentItem == null || !_currentItem.lockRotationX)
                _inspectionPivot.transform.Rotate(Vector3.right,  delta.y * dragRotationDegreesPerPixel, Space.World);
        }
        else if (_currentItem == null || (!_currentItem.disableIdleSpin && !_currentItem.lockRotationY))
        {
            // Continuous idle spin when not dragging.
            _inspectionPivot.transform.Rotate(Vector3.up, EffectiveIdleSpinSpeed * Time.deltaTime, Space.World);
        }

        if (Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            // A deferred result (crafting or device output) exists only inside this panel —
            // its onPickup callback is the only thing that returns it to the inventory.
            // Closing without invoking it would destroy the item, so treat Esc as a
            // confirm for that case. World pickups keep the old cancel behavior
            // (the world object simply stays in place).
            if (_onPickup != null && _worldObject == null)
                ConfirmPickup();
            else
                EndInspection();
            return;
        }
    }

    private void OnDestroy()
    {
        if (_renderTexture != null)
        {
            _renderTexture.Release();
            Destroy(_renderTexture);
        }
    }

    /// <summary>
    /// Shows 3D inspection view. If itemData has no inspectionPrefab, picks up directly.
    /// </summary>
    /// <param name="onPickup">
    /// Optional callback invoked with the item when the player confirms pickup.
    /// When provided, overrides the default <see cref="InventorySystem.AddItem"/> call —
    /// the callback is responsible for adding the item to inventory.
    /// </param>
    public void BeginInspection(ItemData item, GameObject worldObject, System.Action<ItemData> onPickup = null)
    {
        if (item == null) return;

        if (item.inspectionPrefab == null)
        {
            if (onPickup != null)
                onPickup(item);
            else if (!InventorySystem.Instance.AddItem(item))
                return;
            if (worldObject != null && worldObject.TryGetComponent(out PickableItem directPickable))
                directPickable.NotifyPickedUp();
            Destroy(worldObject);
            return;
        }

        _currentItem = item;
        _worldObject = worldObject;
        _onPickup = onPickup;
        _isPreviewMode = false;
        _isInspectOnly = false;
        _mouseWasDragged = false;

        SpawnPreview(item);

        UIManager.Instance?.OpenPanel(inspectionPanel, CursorLockMode.Confined);
        _isInspecting         = true;
        _scaleInTimer         = scaleInDuration;
        _inspectionPivot.transform.localScale = Vector3.zero;
        _ignoreInputThisFrame = true;
        _waitForMouseRelease  = Mouse.current != null && Mouse.current.leftButton.isPressed;
    }

    /// <summary>
    /// Opens a read-only 3D preview of a world object without picking it up.
    /// Shows item name and description. Close with LMB click / RMB / Escape.
    /// The world object stays in the scene and nothing is added to inventory.
    /// </summary>
    public void BeginWorldPreview(ItemData item, GameObject worldObject)
    {
        if (item == null || item.inspectionPrefab == null) return;

        _currentItem     = item;
        _worldObject     = worldObject;
        _onPickup        = null;
        _isPreviewMode   = false; // показываем имя и описание
        _isInspectOnly   = true;
        _mouseWasDragged = false;

        SpawnPreview(item);

        UIManager.Instance?.OpenPanel(inspectionPanel, CursorLockMode.Confined);
        _isInspecting         = true;
        _scaleInTimer         = scaleInDuration;
        _inspectionPivot.transform.localScale = Vector3.zero;
        _ignoreInputThisFrame = true;
        _waitForMouseRelease  = Mouse.current != null && Mouse.current.leftButton.isPressed;
    }

    /// <summary>
    /// Opens a read-only 3D preview of an inventory item (no pickup, no world object).
    /// Close with RMB or Escape.
    /// </summary>
    public void BeginPreview(ItemData item)
    {
        if (item == null || item.inspectionPrefab == null) return;
        if (_isInspecting) return;

        _currentItem   = item;
        _worldObject   = null;
        _isPreviewMode = true;
        _isInspectOnly = false;

        SpawnPreview(item);

        UIManager.Instance?.OpenPanel(inspectionPanel, CursorLockMode.Confined);
        _isInspecting         = true;
        _scaleInTimer         = scaleInDuration;
        _inspectionPivot.transform.localScale = Vector3.zero;
        _ignoreInputThisFrame = true;
        _waitForMouseRelease  = false;
    }

    /// <summary>
    /// Instantiates the inspection prefab as a throwaway visual clone. Many item prefabs
    /// double as world pickups and carry gameplay components (PickableItem, colliders) that
    /// register with SaveManager on Awake — a preview must never do that, as it collides with
    /// the real world object's SaveId. The clone is created under a temporarily inactive holder
    /// so its Awake is deferred, the gameplay components are stripped, and only then is it
    /// activated as a pure visual.
    /// </summary>
    private GameObject InstantiatePreview(GameObject prefab)
    {
        GameObject holder = new GameObject("InspectionHolder");
        holder.SetActive(false);

        GameObject clone = Instantiate(prefab, holder.transform);
        StripPreviewGameplayComponents(clone);

        // Reparent out of the inactive holder; the clone's surviving components run Awake now.
        clone.transform.SetParent(null, worldPositionStays: false);
        clone.transform.SetPositionAndRotation(InspectionOrigin, Quaternion.identity);
        Destroy(holder);
        return clone;
    }

    /// <summary>
    /// Removes save-registering components from a preview clone before it is activated, so it
    /// stays a visual-only object. Uses DestroyImmediate because the strip must complete while
    /// the clone is still inactive — before any Awake/OnEnable could run on reactivation.
    /// </summary>
    private void StripPreviewGameplayComponents(GameObject clone)
    {
        // PickableItem (and any other ISaveable) registers with SaveManager on Awake; a
        // throwaway preview must not, since it shares the world object's SaveId.
        foreach (var behaviour in clone.GetComponentsInChildren<MonoBehaviour>(true))
            if (behaviour is ISaveable)
                DestroyImmediate(behaviour);
    }

    private void SpawnPreview(ItemData item)
    {
        _inspectionInstance = InstantiatePreview(item.inspectionPrefab);
        SetLayerRecursively(_inspectionInstance, _inspectionLayer);

        // Сбрасываем renderingLayerMask на все рендереры клона к Default (1).
        // Предметы из сцены могут использовать нестандартные Light Layers (например, 516),
        // но в изолированной сцене осмотра это не нужно — свой свет осмотра работает
        // с Default rendering layer. Без сброса свет просто не достигает рендерер.
        ResetRenderingLayerMask(_inspectionInstance);

        // Вычисляем геометрический центр модели по bounds всех рендереров.
        // Важно: НЕ инициализируем Bounds с InspectionOrigin — иначе эта точка
        // включается в Encapsulate и тянет center от геометрического центра.
        var renderers = _inspectionInstance.GetComponentsInChildren<Renderer>();
        Bounds bounds;
        if (renderers.Length > 0)
        {
            bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                bounds.Encapsulate(renderers[i].bounds);
        }
        else
        {
            bounds = new Bounds(InspectionOrigin, Vector3.zero);
        }

        Vector3 itemCenter = bounds.center;
        float maxSize = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);

        // Пивот в геометрическом центре — вращение без смещения
        _inspectionPivot = new GameObject("InspectionPivot");
        _inspectionPivot.transform.position = itemCenter;
        _inspectionInstance.transform.SetParent(_inspectionPivot.transform, worldPositionStays: true);
        // Per-item override takes priority over the global initialRotation setting.
        var startRotation = item.useCustomPreviewRotation ? item.previewRotation : initialRotation;
        _inspectionPivot.transform.rotation = Quaternion.Euler(startRotation);

        // Orthographic: размер вида = половина maxSize × множитель.
        // previewScale из ItemData позволяет увеличить/уменьшить модель в превью:
        // больший previewScale → меньший orthographicSize → модель заполняет больше кадра.
        float effectiveScale = item.previewScale > 0f ? item.previewScale : 1f;
        inspectionCamera.orthographicSize = maxSize * framingMultiplier * 0.5f / effectiveScale;
        inspectionCamera.transform.position = itemCenter + new Vector3(0f, 0f, -5f);
        inspectionCamera.transform.LookAt(itemCenter);

        // Создаём основное освещение (Key Light)
        _inspectionLight = new GameObject("InspectionLight_Key");
        var lightKey = _inspectionLight.AddComponent<Light>();
        lightKey.type      = LightType.Point;
        lightKey.range     = 10f;
        lightKey.intensity = 5f;
        lightKey.color     = Color.white;
        // Освещаем все rendering layers — предметы из сцены могут использовать
        // нестандартные Light Layers (например, бутылки с маской 516).
        lightKey.renderingLayerMask = -1;
        _inspectionLight.transform.position = itemCenter + new Vector3(1f, 1.5f, -2f);

        // Создаём контурное освещение (Rim/Fill Light) для подчеркивания граней
        _inspectionLightRim = new GameObject("InspectionLight_Rim");
        var lightRim = _inspectionLightRim.AddComponent<Light>();
        lightRim.type      = LightType.Point;
        lightRim.range     = 10f;
        lightRim.intensity = 3f;
        lightRim.color     = new Color(0.9f, 0.95f, 1f);
        lightRim.renderingLayerMask = -1;
        _inspectionLightRim.transform.position = itemCenter + new Vector3(-1.5f, 0.5f, 1f);

        // Создаём Reflection Probe для отражений на стекле и металле
        _inspectionProbe = new GameObject("InspectionReflectionProbe");
        _inspectionProbe.transform.position = itemCenter;
        var probe = _inspectionProbe.AddComponent<ReflectionProbe>();
        probe.mode            = UnityEngine.Rendering.ReflectionProbeMode.Realtime;
        probe.refreshMode     = UnityEngine.Rendering.ReflectionProbeRefreshMode.EveryFrame;
        probe.importance      = 1;
        probe.intensity       = 2.5f; // Повышенная интенсивность отражений
        probe.size            = Vector3.one * 10f;
        probe.cullingMask     = 1 << _inspectionLayer; 
        probe.clearFlags      = UnityEngine.Rendering.ReflectionProbeClearFlags.SolidColor;
        probe.backgroundColor = new Color(0.35f, 0.35f, 0.4f, 1f); // Светло-серый/голубой фон для бликов

        itemNameText.text = item.LocalizedName;

        // В режиме превью из инвентаря название не показываем —
        // игрок уже видел его в тултипе слота.
        // Также скрываем название, когда открыт бар инвентаря загадки —
        // иначе оно перекрывается панелью и выглядит обрезанным.
        bool hideTexts = _isPreviewMode ||
                         (PuzzleInventoryBar.Instance != null && PuzzleInventoryBar.Instance.IsOpen);
        itemNameText.gameObject.SetActive(!hideTexts);

        if (descriptionText != null)
        {
            descriptionText.text    = hideTexts ? string.Empty : item.LocalizedDescription;
            descriptionText.gameObject.SetActive(!hideTexts);
        }

        // Переприсваиваем текстуру на случай если ссылка была сброшена
        inspectionCamera.targetTexture = _renderTexture;
        previewImage.texture           = _renderTexture;
        inspectionCamera.gameObject.SetActive(true);
    }

    /// <summary>
    /// Forcibly closes a preview-mode inspection without touching the inventory or world object.
    /// Called by InventoryUI when the inventory is closed while preview is active.
    /// Does nothing if not currently in preview mode.
    /// </summary>
    public void CancelPreviewIfActive()
    {
        if (_isInspecting && (_isPreviewMode || _isInspectOnly))
            EndInspection();
    }

    /// <summary>Adds item to inventory and closes the inspection view.</summary>
    public void ConfirmPickup()
    {
        if (_currentItem == null) return;

        // Inspect-only: close without adding to inventory or destroying the world object.
        if (_isInspectOnly)
        {
            EndInspection();
            return;
        }

        // Capture locals before EndInspection clears them.
        bool                    wasPreview = _isPreviewMode;
        ItemData                item       = _currentItem;
        GameObject              worldObj   = _worldObject;
        System.Action<ItemData> onPickup   = _onPickup;

        // Consume state immediately: EndInspection closes the panel and re-enables
        // player input, so a same-frame tap (iOS fast touch) could otherwise hit
        // FPSController while the raycast still sees the not-yet-destroyed collider.
        // Clearing _currentItem makes any second ConfirmPickup a no-op.
        _currentItem = null;

        // Close the panel first so _isInspecting is false before the callback fires.
        // This allows callbacks (e.g. TryShowNextResult) to open the next inspection immediately.
        EndInspection();

        if (wasPreview) return;

        if (onPickup != null)
        {
            onPickup(item);
        }
        else
        {
            if (!InventorySystem.Instance.AddItem(item))
                return; // Inventory full — world object stays.
        }

        if (worldObj != null && worldObj.TryGetComponent(out PickableItem pickable))
            pickable.NotifyPickedUp();
        if (worldObj != null) Destroy(worldObj);

        // Per-item override wins; fall back to the global pickup clip.
        var clipToPlay = item.pickupClip != null ? item.pickupClip : pickupClip;
        AudioManager.Instance?.PlaySFX(clipToPlay);
    }

    /// <summary>Closes the inspection without picking up the item.</summary>
    public void CancelInspection()
    {
        // Cancelling is no longer supported — the item is always picked up.
        ConfirmPickup();
    }

    private void EndInspection()
    {
        _isInspecting  = false;
        _isPreviewMode = false;
        _isInspectOnly = false;
        _onPickup      = null;

        // Восстанавливаем текстовые элементы — они могли быть скрыты в режиме превью
        if (itemNameText != null)
            itemNameText.gameObject.SetActive(true);
        if (descriptionText != null)
            descriptionText.gameObject.SetActive(true);

        // Уничтожаем пивот — instance уничтожится как дочерний объект
        if (_inspectionPivot != null)
        {
            Destroy(_inspectionPivot);
            _inspectionPivot = null;
            _inspectionInstance = null;
        }

        if (_inspectionLight != null)
        {
            Destroy(_inspectionLight);
            _inspectionLight = null;
        }

        if (_inspectionLightRim != null)
        {
            Destroy(_inspectionLightRim);
            _inspectionLightRim = null;
        }

        if (_inspectionProbe != null)
        {
            Destroy(_inspectionProbe);
            _inspectionProbe = null;
        }

        inspectionCamera.gameObject.SetActive(false);
        UIManager.Instance?.ClosePanel(inspectionPanel);

        _currentItem = null;
        _worldObject = null;
    }

    private static void SetLayerRecursively(GameObject obj, int layer)
    {
        if (layer == -1) return;
        obj.layer = layer;
        foreach (Transform child in obj.transform)
            SetLayerRecursively(child.gameObject, layer);
    }

    /// <summary>
    /// Resets the URP rendering layer mask on all Renderer components in the hierarchy to
    /// Default (1). World objects may carry non-standard Light Layers (e.g. 516) for scene
    /// lighting, but the inspection preview has its own lights that operate on Default.
    /// Without this reset, objects with custom rendering layers appear unlit (black) in
    /// the preview because the inspection lights don't match their rendering layer mask.
    /// </summary>
    private static void ResetRenderingLayerMask(GameObject obj)
    {
        foreach (var rend in obj.GetComponentsInChildren<Renderer>(includeInactive: true))
            rend.renderingLayerMask = 1; // Default
    }
}
