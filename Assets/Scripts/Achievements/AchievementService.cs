using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// Persistent achievement progress. Deliberately independent of SaveManager: slot
/// saves are wiped by New Game and by the end-game credits, while achievements must
/// survive both — the state lives in its own achievements.json in persistentDataPath
/// and is written synchronously on every change (the file is tiny).
///
/// Pure static class (same pattern as SaveManager's static API): no scene objects,
/// works in the start menu and in gameplay. Game systems report progress through the
/// Report* methods (wired by AchievementTracker); UI subscribes to Started / Unlocked /
/// StateChanged. The achievement catalog comes from AchievementDefinition assets under
/// any Resources folder at "Achievements", registered by the tracker at startup.
///
/// "Started" is derived state (progress &gt; 0 and not unlocked) and is not stored; the
/// corresponding toast fires only for progress earned in the current session.
/// </summary>
public static class AchievementService
{
    private const string FileName = "achievements.json";
    private const int CurrentVersion = 1;

    /// <summary>Raised when an achievement receives its first progress in this session (progress 0 → 1).</summary>
    public static event Action<AchievementDefinition> Started;

    /// <summary>Raised when an achievement reaches its target.</summary>
    public static event Action<AchievementDefinition> Unlocked;

    /// <summary>Raised after any state change (progress, unlock, reset) — the list screen rebuilds on it.</summary>
    public static event Action StateChanged;

    private static readonly List<AchievementDefinition> _definitions = new();
    private static AchievementSaveData _state;
    private static readonly HashSet<string> _unlocked = new();
    private static readonly HashSet<string> _solvedPuzzles = new();
    private static readonly HashSet<string> _visitedRooms = new();
    private static readonly HashSet<string> _startedAnnounced = new();
    private static int _roomTarget = -1;
    private static bool _loaded;

    /// <summary>Registered achievement catalog (set by AchievementTracker at startup).</summary>
    public static IReadOnlyList<AchievementDefinition> Definitions => _definitions;

    // ── Catalog registration ─────────────────────────────────────────────────

    /// <summary>Sets the achievement catalog. Re-evaluates pending state afterwards so
    /// counters loaded from disk can immediately unlock achievements.</summary>
    public static void RegisterDefinitions(IEnumerable<AchievementDefinition> definitions)
    {
        _definitions.Clear();
        if (definitions != null)
            foreach (var definition in definitions)
                if (definition != null && !string.IsNullOrEmpty(definition.Id))
                    _definitions.Add(definition);

        EnsureLoaded();
        ReevaluateAll(saveIfChanged: false);
    }

    // ── Query API (UI) ───────────────────────────────────────────────────────

    public static bool IsUnlocked(AchievementDefinition definition)
    {
        EnsureLoaded();
        return definition != null && _unlocked.Contains(definition.Id);
    }

    /// <summary>Derived state: some progress exists but the achievement is not unlocked yet.</summary>
    public static bool IsStarted(AchievementDefinition definition)
        => !IsUnlocked(definition) && GetProgress(definition) > 0;

    /// <summary>Current progress value; <paramref name="target"/> receives the completion target
    /// (for RoomsVisited it is the room count discovered at runtime).</summary>
    public static int GetProgress(AchievementDefinition definition, out int target)
    {
        EnsureLoaded();
        target = GetTarget(definition);
        return definition == null ? 0 : GetProgress(definition);
    }

    // ── Report API (gameplay, wired by AchievementTracker) ───────────────────

    /// <summary>Reports a solved puzzle. <paramref name="puzzleId"/> is the SaveId already
    /// passed to ProgressLogger.Log("puzzle_solved", ...).</summary>
    public static void ReportPuzzleSolved(string puzzleId)
    {
        EnsureLoaded();
        if (string.IsNullOrEmpty(puzzleId) || !_solvedPuzzles.Add(puzzleId))
            return;

        _state.puzzlesSolved = _solvedPuzzles.Count;
        _state.solvedPuzzleIds = new List<string>(_solvedPuzzles).ToArray();
        ReevaluateAll(saveIfChanged: true);
    }

    public static void ReportDoorOpened()
    {
        EnsureLoaded();
        _state.doorsOpened++;
        ReevaluateAll(saveIfChanged: true);
    }

    public static void ReportItemPickedUp()
    {
        EnsureLoaded();
        _state.itemsPicked++;
        ReevaluateAll(saveIfChanged: true);
    }

    /// <summary>Reports the current rune pouch count. Runes only accumulate, so the
    /// stored value keeps the maximum seen (OnRunesChanged also fires on removals).</summary>
    public static void ReportRunesCollected(int count)
    {
        EnsureLoaded();
        int newTotal = Mathf.Max(_state.runesCollected, count);
        if (newTotal == _state.runesCollected) return;

        _state.runesCollected = newTotal;
        ReevaluateAll(saveIfChanged: true);
    }

    /// <summary>Reports a visited room. <paramref name="totalRooms"/> is the room count
    /// discovered in the scene — it becomes the completion target for RoomsVisited achievements.</summary>
    public static void ReportRoomVisited(string roomName, int totalRooms)
    {
        EnsureLoaded();
        if (totalRooms > _roomTarget) _roomTarget = totalRooms;
        if (string.IsNullOrEmpty(roomName) || !_visitedRooms.Add(roomName) || _roomTarget <= 0)
        {
            // Before the room count is discovered the target is unknown — the
            // visit is recorded, but the achievement must not unlock early.
            if (_visitedRooms.Count > 0 && _roomTarget > 0)
                ReevaluateAll(saveIfChanged: true);
            return;
        }
        _state.visitedRooms = new List<string>(_visitedRooms).ToArray();
        ReevaluateAll(saveIfChanged: true);
    }

    public static void ReportGameFinished()
    {
        EnsureLoaded();
        if (_state.gameFinished) return;

        _state.gameFinished = true;
        ReevaluateAll(saveIfChanged: true);
    }

    // ── Reset ────────────────────────────────────────────────────────────────

    /// <summary>Wipes all achievement progress (file + in-memory state). Called from the
    /// achievements screen; slot saves are not touched.</summary>
    public static void ResetAll()
    {
        _state = CreateFreshState();
        RebuildLookups();
        _startedAnnounced.Clear();
        _roomTarget = -1;

        string path = GetFilePath();
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[Achievements] Failed to delete {path}: {e.Message}");
        }

        StateChanged?.Invoke();
    }

    // ── Internals ────────────────────────────────────────────────────────────

    private static string GetFilePath() => Path.Combine(Application.persistentDataPath, FileName);

    private static AchievementSaveData CreateFreshState() => new()
    {
        version = CurrentVersion,
        unlockedIds = Array.Empty<string>(),
        solvedPuzzleIds = Array.Empty<string>(),
        visitedRooms = Array.Empty<string>()
    };

    private static void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;

        string path = GetFilePath();
        if (File.Exists(path))
        {
            try
            {
                _state = JsonUtility.FromJson<AchievementSaveData>(File.ReadAllText(path));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Achievements] Save file is corrupt, starting fresh: {e.Message}");
            }
        }

        if (_state == null || _state.version != CurrentVersion)
            _state = CreateFreshState();

        RebuildLookups();

        // Achievements already in progress when this session started must not fire
        // the "started" toast again on their next increment.
        foreach (var definition in _definitions)
            if (GetProgress(definition) > 0 && !_unlocked.Contains(definition.Id))
                _startedAnnounced.Add(definition.Id);
    }

    /// <summary>Rebuilds the lookup sets after a load or reset (JsonUtility fills arrays, not sets).</summary>
    private static void RebuildLookups()
    {
        _unlocked.Clear();
        foreach (string id in _state.unlockedIds) _unlocked.Add(id);

        _solvedPuzzles.Clear();
        foreach (string id in _state.solvedPuzzleIds) _solvedPuzzles.Add(id);

        _visitedRooms.Clear();
        foreach (string room in _state.visitedRooms) _visitedRooms.Add(room);
    }

    private static int GetProgress(AchievementDefinition definition)
    {
        if (definition == null) return 0;
        return definition.Type switch
        {
            AchievementDefinition.CounterType.PuzzlesDistinct => _state.puzzlesSolved,
            AchievementDefinition.CounterType.PuzzlesSet => CountSolvedFromSet(definition),
            AchievementDefinition.CounterType.ItemsPicked => _state.itemsPicked,
            AchievementDefinition.CounterType.RoomsVisited => _visitedRooms.Count,
            AchievementDefinition.CounterType.DoorsOpened => _state.doorsOpened,
            AchievementDefinition.CounterType.RunesCollected => _state.runesCollected,
            AchievementDefinition.CounterType.GameFinished => _state.gameFinished ? 1 : 0,
            _ => 0
        };
    }

    private static int GetTarget(AchievementDefinition definition)
    {
        if (definition == null) return 1;
        if (definition.Type == AchievementDefinition.CounterType.PuzzlesSet)
            return Mathf.Max(1, definition.RequiredPuzzleIds.Length);
        if (definition.Type == AchievementDefinition.CounterType.RoomsVisited && _roomTarget > 0)
            return _roomTarget;
        return Mathf.Max(1, definition.Target);
    }

    private static int CountSolvedFromSet(AchievementDefinition definition)
    {
        int count = 0;
        foreach (string puzzleId in definition.RequiredPuzzleIds)
            if (_solvedPuzzles.Contains(puzzleId)) count++;
        return count;
    }

    /// <summary>Recomputes every achievement and fires Started/Unlocked. Saving is cheap
    /// (a few hundred bytes) and synchronous — progress must never be lost to a crash.</summary>
    private static void ReevaluateAll(bool saveIfChanged)
    {
        bool changed = false;
        foreach (var definition in _definitions)
            changed |= Evaluate(definition);

        if (saveIfChanged || changed) Save();
        if (changed) StateChanged?.Invoke();
    }

    private static bool Evaluate(AchievementDefinition definition)
    {
        if (definition == null || _unlocked.Contains(definition.Id)) return false;

        int progress = GetProgress(definition);
        if (progress <= 0) return false;

        if (progress >= GetTarget(definition))
        {
            _unlocked.Add(definition.Id);
            _state.unlockedIds = new List<string>(_unlocked).ToArray();
            Unlocked?.Invoke(definition);
            return true;
        }

        if (!_startedAnnounced.Contains(definition.Id))
        {
            _startedAnnounced.Add(definition.Id);
            Started?.Invoke(definition);
        }
        return false;
    }

    private static void Save()
    {
        try
        {
            File.WriteAllText(GetFilePath(), JsonUtility.ToJson(_state));
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[Achievements] Failed to write save: {e.Message}");
        }
    }

    [Serializable]
    private class AchievementSaveData
    {
        public int version;
        public string[] unlockedIds = Array.Empty<string>();
        public int puzzlesSolved;
        public string[] solvedPuzzleIds = Array.Empty<string>();
        public int itemsPicked;
        public int doorsOpened;
        public int runesCollected;
        public string[] visitedRooms = Array.Empty<string>();
        public bool gameFinished;
    }
}
