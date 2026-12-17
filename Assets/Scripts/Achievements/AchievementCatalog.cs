using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Achievement catalog loaded from Resources. Registered into AchievementService by
/// the scene tracker (AchievementTracker) in the Game scene; the start menu has no
/// tracker, so it loads the catalog itself through EnsureRegistered.
/// </summary>
public static class AchievementCatalog
{
    /// <summary>Resources subfolder holding the AchievementDefinition assets.</summary>
    public const string ResourcePath = "Achievements";

    private static bool _registered;

    /// <summary>Registers the catalog into the service once per session. Safe to call
    /// from any scene — the menu calls this before reading definitions.</summary>
    public static void EnsureRegistered()
    {
        if (_registered) return;
        _registered = true;

        var definitions = new List<AchievementDefinition>();
        foreach (var definition in Resources.LoadAll<AchievementDefinition>(ResourcePath))
            definitions.Add(definition);

        AchievementService.RegisterDefinitions(definitions);
    }
}
