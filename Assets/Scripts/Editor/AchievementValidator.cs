using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Editor-time integrity check for the achievement catalog. PuzzlesSet achievements
/// reference puzzle SaveIds as bare strings, and a typo or a renamed puzzle makes
/// the achievement silently unreachable (the UI shows 2/3 forever, nothing errors).
/// This menu item collects every SaveId the game can actually report and verifies
/// each RequiredPuzzleIds entry against it:
/// - serialized _saveId fields in scenes and prefabs (the PuzzleModeController /
///   FifteenPuzzleManager / MechanicalLock family — the same ids saved into slot files);
/// - string literals in Log("puzzle_solved", "...") calls (hardcoded puzzle ids).
/// Run after adding or editing PuzzlesSet achievements: Tools → Escape → Validate Achievements.
/// </summary>
public static class AchievementValidator
{
    private static readonly string[] AssetSearchPatterns =
    {
        "*.unity",
        "*.prefab"
    };

    // Serialized private field on puzzle scripts, YAML form "_saveId: electric_puzzle".
    private static readonly Regex SaveIdFieldRegex =
        new(@"_saveId:\s*(\S+)", RegexOptions.Compiled);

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
            if (definition.Type != AchievementDefinition.CounterType.PuzzlesSet)
                continue;

            if (definition.RequiredPuzzleIds.Length == 0)
            {
                Debug.LogWarning($"[Achievements] '{definition.Id}' is PuzzlesSet but has no RequiredPuzzleIds — it can never unlock.", definition);
                problemCount++;
                continue;
            }

            foreach (string puzzleId in definition.RequiredPuzzleIds)
            {
                if (string.IsNullOrEmpty(puzzleId))
                {
                    Debug.LogWarning($"[Achievements] '{definition.Id}' has an empty entry in RequiredPuzzleIds.", definition);
                    problemCount++;
                }
                else if (!knownIds.Contains(puzzleId))
                {
                    Debug.LogWarning($"[Achievements] '{definition.Id}' references puzzle id '{puzzleId}' which no scene, prefab or puzzle_solved call reports — the achievement is unreachable.", definition);
                    problemCount++;
                }
            }
        }

        if (problemCount == 0)
            Debug.Log($"[Achievements] Validation passed: every PuzzlesSet reference resolves ({knownIds.Count} known puzzle ids).");
        else
            Debug.LogError($"[Achievements] Validation found {problemCount} problem(s) — see warnings above.");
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
            foreach (string line in File.ReadLines(path))
                foreach (Match match in regex.Matches(line))
                    ids.Add(match.Groups[1].Value);
        }
        catch (IOException)
        {
            // A file locked by another process — validation is advisory, skip it.
        }
    }
}
