using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Editor utility that creates one AchievementDefinition asset per achievement in
/// the game's catalog, under Assets/Data/Resources/Achievements (a Resources
/// folder, so AchievementCatalog can load the list at runtime and the start-menu
/// screen can read it without a scene tracker). Re-running fills only the missing
/// assets — hand-edited ones are left alone. Run after changing the catalog:
/// Tools → Escape → Generate Achievements.
/// </summary>
public static class AchievementCatalogGenerator
{
    private const string AssetsFolder = "Assets/Data/Resources/Achievements";

    private static readonly (string id, AchievementDefinition.CounterType type, int target, string[] requiredIds, string[] requiredDoorIds)[] Catalog =
    {
        ("first_door",  AchievementDefinition.CounterType.DoorsSet,        1,  null, new[] { "door_room7_main" }),
        ("rune_master", AchievementDefinition.CounterType.RunesCollected, 24, null, null),
    };
    [MenuItem("Tools/Escape/Generate Achievements")]
    private static void Generate()
    {
        if (!AssetDatabase.IsValidFolder(AssetsFolder))
        {
            string resourceParent = Path.GetDirectoryName(AssetsFolder);
            string resourcesName = Path.GetFileName(AssetsFolder);
            if (!AssetDatabase.IsValidFolder(resourceParent))
            {
                string grandParent = Path.GetDirectoryName(resourceParent);
                AssetDatabase.CreateFolder(grandParent, Path.GetFileName(resourceParent));
            }
            AssetDatabase.CreateFolder(resourceParent, resourcesName);
        }

        int created = 0;
        foreach (var entry in Catalog)
        {
            string path = $"{AssetsFolder}/{entry.id}.asset";
            if (AssetDatabase.LoadAssetAtPath<AchievementDefinition>(path) != null)
                continue; // hand-edited or already generated — leave it alone

            var asset = ScriptableObject.CreateInstance<AchievementDefinition>();
            AssetDatabase.CreateAsset(asset, path);

            // Serialized fields are private — set them through SerializedObject.
            // enumValueIndex is the position in the enum's NAME list, not the enum
            // value — it breaks if someone reorders CounterType. Resolve the index
            // from the name so the generated asset always carries the intended type.
            var so = new SerializedObject(asset);
            so.FindProperty("_id").stringValue = entry.id;
            var counterTypeProperty = so.FindProperty("_counterType");
            string[] counterTypeNames = counterTypeProperty.enumNames;
            int typeIndex = System.Array.IndexOf(counterTypeNames, entry.type.ToString());
            if (typeIndex < 0)
            {
                Debug.LogError($"[Achievements] CounterType '{entry.type}' not found in the enum — asset {entry.id} left at its default type.");
            }
            else
            {
                counterTypeProperty.enumValueIndex = typeIndex;
            }
            if (entry.target > 0) so.FindProperty("_target").intValue = entry.target;
            if (entry.requiredIds != null)
            {
                var array = so.FindProperty("_requiredPuzzleIds");
                array.arraySize = entry.requiredIds.Length;
                for (int i = 0; i < entry.requiredIds.Length; i++)
                    array.GetArrayElementAtIndex(i).stringValue = entry.requiredIds[i];
            }
            if (entry.requiredDoorIds != null)
            {
                var array = so.FindProperty("_requiredDoorIds");
                array.arraySize = entry.requiredDoorIds.Length;
                for (int i = 0; i < entry.requiredDoorIds.Length; i++)
                    array.GetArrayElementAtIndex(i).stringValue = entry.requiredDoorIds[i];
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);

            created++;
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[Achievements] Catalog generated: {created} new asset(s) in {AssetsFolder}.");
    }
}
