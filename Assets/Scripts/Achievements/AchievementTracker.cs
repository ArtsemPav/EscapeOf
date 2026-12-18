using Escape.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Wires the AchievementService to the gameplay event sources and registers the
/// achievement catalog. Attach to the GameManager GameObject in the Game scene:
/// gameplay events (puzzles, pickups, rooms) only exist there, while the service
/// itself is scene-independent.
///
/// Sources (all existing events, no gameplay code is touched):
/// - ProgressLogger.PuzzleSolved (carries the puzzle SaveId);
/// - DoorInteraction.DoorOpened (carries the door SaveId — DoorsSet achievements
///   count only their listed doors, e.g. first_door = door_room7_main);
/// - PickableItem.AnyItemPickedUp (static event raised from NotifyPickedUp);
/// - InventorySystem.OnRunesChanged (rune pouch count);
/// - RoomVisibilityManager.CurrentRoomChanged;
/// - EndGameCreditsView.GameFinished.
/// </summary>
[DefaultExecutionOrder(-9)]
public class AchievementTracker : MonoBehaviour
{
    private RoomVisibilityManager _trackedRoomManager;
    private InventorySystem _trackedInventory;

    private void Awake()
    {
        // The catalog lives in a Resources folder, so the menu (which has no
        // scene tracker) can also read it for its achievements screen.
        AchievementCatalog.EnsureRegistered();

        ProgressLogger.PuzzleSolved += OnPuzzleSolved;
        DoorInteraction.DoorOpened += OnDoorOpened;
        EndGameCreditsView.GameFinished += OnGameFinished;
        PickableItem.AnyItemPickedUp += OnItemPickedUp;
        SceneManager.sceneLoaded += OnSceneLoaded;
        TrackRoomManager();
        TrackInventory();
    }

    private void OnDestroy()
    {
        ProgressLogger.PuzzleSolved -= OnPuzzleSolved;
        DoorInteraction.DoorOpened -= OnDoorOpened;
        EndGameCreditsView.GameFinished -= OnGameFinished;
        PickableItem.AnyItemPickedUp -= OnItemPickedUp;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        UnsubscribeRoomManager();
        UnsubscribeInventory();
    }

    // ── Late subscriptions ───────────────────────────────────────────────────

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // RoomVisibilityManager lives in the Game scene and may appear after
        // this tracker initializes.
        TrackRoomManager();
        TrackInventory();
    }

    private void TrackRoomManager()
    {
        if (_trackedRoomManager != null) return;
        var manager = RoomVisibilityManager.Instance;
        if (manager == null) return;

        _trackedRoomManager = manager;
        manager.CurrentRoomChanged += OnRoomChanged;
        OnRoomChanged(manager.CurrentRoomName); // catch the starting room
    }

    private void UnsubscribeRoomManager()
    {
        if (_trackedRoomManager == null) return;
        _trackedRoomManager.CurrentRoomChanged -= OnRoomChanged;
        _trackedRoomManager = null;
    }

    private void TrackInventory()
    {
        if (_trackedInventory != null) return;
        var inventory = InventorySystem.Instance;
        if (inventory == null) return;

        _trackedInventory = inventory;
        inventory.OnRunesChanged += OnRunesChanged;
        OnRunesChanged(); // catch runes restored from the save at load time
    }

    private void UnsubscribeInventory()
    {
        if (_trackedInventory == null) return;
        _trackedInventory.OnRunesChanged -= OnRunesChanged;
        _trackedInventory = null;
    }

    // ── Handlers ─────────────────────────────────────────────────────────────

    private void OnPuzzleSolved(string puzzleId) => AchievementService.ReportPuzzleSolved(puzzleId);

    private void OnDoorOpened(string doorSaveId) => AchievementService.ReportDoorOpened(doorSaveId);

    private void OnItemPickedUp() => AchievementService.ReportItemPickedUp();

    private void OnRoomChanged(string roomName)
        => AchievementService.ReportRoomVisited(roomName, RoomVisibilityManager.DiscoveredRoomCount);

    private void OnRunesChanged() =>
        AchievementService.ReportRunesCollected(
            _trackedInventory != null ? _trackedInventory.CollectedRuneCount : 0);

    private void OnGameFinished() => AchievementService.ReportGameFinished();
}
