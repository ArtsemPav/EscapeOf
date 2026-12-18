using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Editor-time integrity check for the achievement catalog. PuzzlesSet and DoorsSet
/// achievements reference SaveIds as bare strings, and a typo or a renamed puzzle/door
/// makes the achievement silently unreachable (the UI shows 2/3 forever, nothing errors).
/// This menu item collects every SaveId the game can actually report and verifies each
/// RequiredPuzzleIds / RequiredDoorIds entry against it:
/// - serialized _saveId fields in scenes and prefabs (the PuzzleModeController /
///   FifteenPuzzleManager / MechanicalLock / DoorInteraction family — the same ids
///   saved into slot files);
/// - string literals in Log("puzzle_solved", "...") calls (hardcoded puzzle ids).
/// Run after adding or editing PuzzlesSet/DoorsSet achievements: Tools → Escape → Validate Achievements.
/// </summary>
public static class AchievementValidator
{
    private static readonly string[] AssetSearchPatterns =
    {
        "*.unity",
        "*.prefab"
    };

    // Serialized private field on puzzle scripts, YAML form "_saveId: electric_puzzle".
    // Prefab overrides serialize it as a line pair — "propertyPath: _saveId" followed by
    // "value: door_room7_main" — which the inline regex cannot catch: door ids often exist
    // ONLY as overrides (the room prefabs set them on the shared door prefab instance).
    private static readonly Regex SaveIdFieldRegex =
        new(@"_saveId:\s*(\S+)", RegexOptions.Compiled);

    private static readonly Regex PrefabOverridePropertyRegex =
        new(@"propertyPath:\s*_saveId\s*$", RegexOptions.Compiled);

    private static readonly Regex PrefabOverrideValueRegex =
        new(@"value:\s*(\S+)", RegexOptions.Compiled);

    private static readonly Regex PuzzleSolvedLiteralRegex =
        new(@"Log\(\s*""puzzle_solved""\s*,\s*""([^""]+)""", RegexOptions.Compiled);

    [MenuItem("Tools/Escape/Validate Achievements")]
    private static void Validate()
    {
        var knownIds = new HashSet<string>(CollectSceneSaveIds());
        CollectSourceSaveIds(knownIds);

        int problemCount = 0;
        foreach (var definition in AchievementCatalog.EnsureCatalogLoadedForValidation())
        {
            if (definition.Type == AchievementDefinition.CounterType.PuzzlesSet)
                problemCount += ValidateSetEntries(definition, definition.RequiredPuzzleIds, "RequiredPuzzleIds", knownIds);
            else if (definition.Type == AchievementDefinition.CounterType.DoorsSet)
                problemCount += ValidateSetEntries(definition, definition.RequiredDoorIds, "RequiredDoorIds", knownIds);
        }

        if (problemCount == 0)
            Debug.Log($"[Achievements] Validation passed: every PuzzlesSet/DoorsSet reference resolves ({knownIds.Count} known ids).");
        else
            Debug.LogError($"[Achievements] Validation found {problemCount} problem(s) — see warnings above.");
    }

    /// <summary>Checks one definition's set entries (puzzle or door ids) against the
    /// known SaveIds collected from scenes, prefabs and source literals.</summary>
    private static int ValidateSetEntries(AchievementDefinition definition, string[] requiredIds, string fieldName, HashSet<string> knownIds)
    {
        if (requiredIds.Length == 0)
        {
            Debug.LogWarning($"[Achievements] '{definition.Id}' is {definition.Type} but has no {fieldName} — it can never unlock.", definition);
            return 1;
        }

        int problems = 0;
        foreach (string id in requiredIds)
        {
            if (string.IsNullOrEmpty(id))
            {
                Debug.LogWarning($"[Achievements] '{definition.Id}' has an empty entry in {fieldName}.", definition);
                problems++;
            }
            else if (!knownIds.Contains(id))
            {
                Debug.LogWarning($"[Achievements] '{definition.Id}' references id '{id}' which no scene, prefab or puzzle_solved call reports — the achievement is unreachable.", definition);
                problems++;
            }
        }
        return problems;
    }

    /// <summary>Reads serialized _saveId values from every scene and prefab in the
    /// project. Scans the YAML text instead of loading assets — fast, and it also
    /// catches ids in scenes that are not part of the build settings.</summary>
    private static HashSet<string> CollectSceneSaveIds()
    {
        var ids = new HashSet<string>();
        foreach (string pattern in AssetSearchPatterns)
            foreach (string path in Directory.GetFiles(Application.dataPath, pattern, SearchOption.AllDirectories))
                CollectFromFile(path, SaveIdFieldRegex, ids);
        return ids;
    }

    /// <summary>Hardcoded ids from Log("puzzle_solved", "literal") calls in source.</summary>
    private static void CollectSourceSaveIds(HashSet<string> ids)
    {
        foreach (string path in Directory.GetFiles(Application.dataPath, "*.cs", SearchOption.AllDirectories))
            CollectFromFile(path, PuzzleSolvedLiteralRegex, ids);
    }

    private static void CollectFromFile(string path, Regex regex, HashSet<string> ids)
    {
        try
        {
            bool previousLineWasSaveIdOverride = false;
            foreach (string line in File.ReadLines(path))
            {
                foreach (Match match in regex.Matches(line))
                    ids.Add(match.Groups[1].Value);

                // Prefab override pairs: remember the propertyPath line, take the value
                // from the next one that follows it.
                if (PrefabOverridePropertyRegex.IsMatch(line))
                {
                    previousLineWasSaveIdOverride = true;
                    continue;
                }
                if (previousLineWasSaveIdOverride)
                {
                    previousLineWasSaveIdOverride = false;
                    Match valueMatch = PrefabOverrideValueRegex.Match(line);
                    if (valueMatch.Success) ids.Add(valueMatch.Groups[1].Value);
                }
            }
        }
        catch (IOException)
        {
            // A file locked by another process — validation is advisory, skip it.
        }
    }
}
