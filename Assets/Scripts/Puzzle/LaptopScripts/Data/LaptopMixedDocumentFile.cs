using System;
using TMPro;
using UnityEngine;

namespace EscapeOf.Puzzle.Laptop
{
    /// <summary>
    /// Mixed-content laptop document: its own content prefab holds the baked layout
    /// (TMP texts, sprites, separators), while this asset keeps the document identity
    /// (file id, icon, name) and the source strings for the prefab's text fields.
    /// </summary>
    [CreateAssetMenu(fileName = "NewMixedDocumentFile", menuName = "Laptop/Mixed Document File")]
    public class LaptopMixedDocumentFile : LaptopFileData
    {
        [Tooltip("Prefab instantiated into the document window's content area. Its TMP_Text " +
                 "children are filled with the asset's text blocks in hierarchy order.")]
        [SerializeField] private GameObject contentPrefab;

        [Tooltip("Source texts for the content prefab's TMP fields, in the order the TMP_Text " +
                 "components appear in the prefab hierarchy.")]
        [TextArea(5, 30)]
        [SerializeField] private string[] textBlocks = Array.Empty<string>();

        [Tooltip("Localization prefix for text blocks: key 'laptop.<prefix>.block<n>' (n from 0, counting " +
                 "only text blocks). When the key exists in the table, the translated text replaces the original. " +
                 "Empty — original text is always used.")]
        public string localizationPrefix;

        public GameObject ContentPrefab => contentPrefab;
        public int TextBlockCount => textBlocks != null ? textBlocks.Length : 0;

        /// <summary>Returns the source text of the text block, or empty string when out of range.</summary>
        public string GetText(int index)
            => textBlocks != null && index >= 0 && index < textBlocks.Length ? textBlocks[index] : string.Empty;

        /// <summary>
        /// Returns the localized text for the text block with sequential number
        /// <paramref name="textBlockIndex"/> (0-based over text blocks only),
        /// or the original text when the key is missing.
        /// </summary>
        public string GetLocalizedText(int textBlockIndex, string originalText)
        {
            if (string.IsNullOrEmpty(localizationPrefix)) return originalText;
            return Localization.TryGet($"laptop.{localizationPrefix}.block{textBlockIndex}", out string value)
                ? value
                : originalText;
        }

        /// <summary>
        /// Fills every TMP_Text under <paramref name="contentRoot"/> with the localized
        /// text of the matching text block. TMP_Text components are collected with
        /// GetComponentsInChildren (depth-first, hierarchy order), so the asset's
        /// textBlocks array must be kept in the same order.
        /// </summary>
        public void FillContent(Transform contentRoot)
        {
            if (contentRoot == null) return;

            TMP_Text[] fields = contentRoot.GetComponentsInChildren<TMP_Text>(true);
            int count = Mathf.Min(fields.Length, TextBlockCount);
            for (int i = 0; i < count; i++)
                fields[i].text = GetLocalizedText(i, textBlocks[i]);
        }
    }
}