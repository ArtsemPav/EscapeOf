using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace EscapeOf.Puzzle.Laptop
{
    /// <summary>
    /// Window for viewing mixed-content documents: instantiates the document's own
    /// content prefab into the scrollable content area and fills its TMP text fields
    /// with localized texts from the asset.
    /// </summary>
    public class LaptopMixedDocumentWindow : LaptopWindow
    {
        [Header("Display")]
        [SerializeField] private TMP_Text _pageCounter;
        [SerializeField] private ScrollRect _scrollRect;

        private const string PageCounterFormat = "{0} pages";
        private const int PageLayoutPriority = 1;

        private LaptopMixedDocumentFile _docFile;
        private GameObject _contentInstance;
        private Coroutine _sizingRoutine;

        protected override void OnOpen(LaptopFileData file)
        {
            if (!(file is LaptopMixedDocumentFile doc)) return;

            _docFile = doc;
            UpdateDisplay();
        }

        private void UpdateDisplay()
        {
            ClearContent();

            if (_docFile == null || _docFile.ContentPrefab == null ||
                _scrollRect == null || _scrollRect.content == null)
            {
                Debug.LogError("LaptopMixedDocumentWindow: Missing content prefab or scroll rect reference.");
                return;
            }

            _contentInstance = Instantiate(_docFile.ContentPrefab, _scrollRect.content);
            _contentInstance.name = "DocumentContent";

            // Localized/source texts from the asset override the prefab's baked defaults.
            _docFile.FillContent(_contentInstance.transform);

            if (_pageCounter != null)
                _pageCounter.text = string.Format(PageCounterFormat, _docFile.TextBlockCount);

            if (_sizingRoutine != null) StopCoroutine(_sizingRoutine);
            _sizingRoutine = StartCoroutine(SizeImagesWhenLaidOut());
        }

        /// <summary>Sizes image blocks from the laid-out content width, then resets scroll to top.</summary>
        private IEnumerator SizeImagesWhenLaidOut()
        {
            // Wait one frame so the vertical layout pass has produced the final content width.
            yield return null;

            if (_scrollRect == null || _scrollRect.content == null || _contentInstance == null) yield break;

            float contentWidth = _scrollRect.content.rect.width;
            foreach (Image image in _contentInstance.GetComponentsInChildren<Image>(true))
            {
                if (image == null || image.sprite == null) continue;

                var layoutElement = image.GetComponent<LayoutElement>();
                if (layoutElement == null) continue;

                // Fixed size baked in the document prefab (e.g. header portrait) — don't touch.
                if (layoutElement.preferredHeight > 0f) continue;

                float spriteWidth = image.sprite.rect.width;
                float spriteHeight = image.sprite.rect.height;
                if (spriteWidth <= 0f || spriteHeight <= 0f) continue;

                // The layout group controls the width; the height is derived from the
                // sprite aspect ratio. LayoutElement (with raised priority) overrides
                // the Image's own preferred height, otherwise it would equal the
                // sprite's pixel height.
                layoutElement.layoutPriority = PageLayoutPriority;
                layoutElement.preferredHeight = contentWidth * (spriteHeight / spriteWidth);
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(_scrollRect.content);
            Canvas.ForceUpdateCanvases();

            _scrollRect.verticalNormalizedPosition = 1f;
        }

        /// <summary>Destroys the instantiated document content.</summary>
        private void ClearContent()
        {
            if (_sizingRoutine != null)
            {
                StopCoroutine(_sizingRoutine);
                _sizingRoutine = null;
            }

            if (_contentInstance != null)
            {
                Destroy(_contentInstance);
                _contentInstance = null;
            }
        }
    }
}