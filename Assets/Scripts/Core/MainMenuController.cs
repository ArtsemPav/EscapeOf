using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Handles main menu button interactions. Every screen change goes through the
/// shared ScreenFader black overlay: fade to black, swap the visible panel,
/// fade back in. Attach to MainMenuCanvas. Wire buttons via Inspector onClick.
/// Hover and click sounds for every Button under the canvas are provided by
/// the separate MenuButtonSounds component on the same object.
/// </summary>
public class MainMenuController : MonoBehaviour
{
    private const string GameplaySceneName = "Game";
    private const int DefaultSaveSlot = 0;

    [Header("Panels")]
    [Tooltip("Settings panel to show when the Settings button is pressed.")]
    [SerializeField] private GameObject _settingsPanel;

    [Tooltip("Root object of the main menu block, hidden while the settings panel is open.")]
    [SerializeField] private GameObject _menuRoot;

    [Header("New Game Confirmation")]
    [Tooltip("Confirmation dialog shown when New Game is pressed while a save exists. " +
             "Optional: without it New Game wipes the save immediately.")]
    [SerializeField] private NewGameConfirmDialog _newGameConfirmDialog;

    [Header("Loading")]
    [Tooltip("Fake loading screen shown before switching to the gameplay scene.")]
    [SerializeField] private FakeLoadingScreen _loadingScreen;

    [Tooltip("Fade-to-black duration of the new game / load game transition. Should cover the camera loading push (MenuCameraDolly._loadingPushDurationSeconds).")]
    [SerializeField, Min(0.1f)] private float _transitionFadeSeconds = 2.2f;

    [Header("Menu Items")]
    [Tooltip("Load Game button, hidden while no save file exists.")]
    [SerializeField] private GameObject _loadGameButton;

    [Tooltip("Menu camera dolly that plays the push-forward beat on this transition.")]
    [SerializeField] private MenuCameraDolly _cameraDolly;

    [Header("Menu Sounds")]
    [Tooltip("Cinematic boom played when a game transition starts (New Game / Load Game).")]
    [SerializeField] private AudioClip _transitionClip;

    [Tooltip("Transition boom volume on the SFX bus.")]
    [SerializeField] [Range(0f, 1f)] private float _transitionVolume = 1f;

    private GraphicRaycaster _canvasRaycaster;
    private bool _inputLocked;
    private bool _dialogWired;

    private void Awake()
    {
        _canvasRaycaster = GetComponent<GraphicRaycaster>();
    }

    /// <summary>Hides the Load Game button when there is nothing to load, and wires the new-game confirmation dialog.</summary>
    private void Start()
    {
        if (_loadGameButton != null)
        {
            _loadGameButton.SetActive(SaveManager.SlotHasSave(DefaultSaveSlot));
        }

        if (_newGameConfirmDialog != null && !_dialogWired)
        {
            _newGameConfirmDialog.Confirmed += OnNewGameConfirmed;
            _dialogWired = true;
        }
    }

    private void OnDestroy()
    {
        if (_newGameConfirmDialog != null && _dialogWired)
        {
            _newGameConfirmDialog.Confirmed -= OnNewGameConfirmed;
            _dialogWired = false;
        }
    }

    /// <summary>
    /// New Game button: when a save exists, asks the player for confirmation first —
    /// the save is deleted only after the dialog is confirmed.
    /// </summary>
    /// <remarks>The wake-up intro is triggered by SaveManager itself: after the slot
    /// is cleared, SaveManager.Start() in the gameplay scene finds no save and
    /// requests the intro — a single decision point for all entry paths.</remarks>
    public void OnNewGame()
    {
        if (_inputLocked) return;

        // Existing save would be wiped by StartNewGame — confirm first.
        if (SaveManager.SlotHasSave(DefaultSaveSlot))
        {
            if (_newGameConfirmDialog != null)
            {
                _newGameConfirmDialog.Show();
                return;
            }

            Debug.LogWarning("MainMenuController: save exists but no confirm dialog assigned — starting over without confirmation.", this);
        }

        StartNewGame();
    }

    /// <summary>Player confirmed in the dialog: wipe the save and transition.</summary>
    private void OnNewGameConfirmed() => StartNewGame();

    /// <summary>Clears the default save slot and fades to the loading screen.</summary>
    private void StartNewGame()
    {
        SaveManager.StartNewGame(DefaultSaveSlot);
        BeginGameTransition();
    }
    /// <summary>Loads the default save slot into the gameplay scene. Does nothing when no save exists.</summary>
    /// <remarks>Double-checks the save file: after the credits finish, the save
    /// is deleted and the start scene is shown — the finished game must not be
    /// loadable, even if the button was still visible for a frame.</remarks>
    public void OnLoadGame()
    {
        if (_inputLocked) return;

        if (!SaveManager.SlotHasSave(DefaultSaveSlot))
        {
            Debug.LogWarning("MainMenuController: Load skipped — no save file found.", this);
            if (_loadGameButton != null) _loadGameButton.SetActive(false);
            return;
        }

        // The loading screen art matches the building state stored in the save:
        // the powered building art once the electric puzzle has been solved.
        if (_loadingScreen != null)
        {
            BuildingProgressStage stage = LightingSystem.IsPowerActivatedInSave(DefaultSaveSlot)
                ? BuildingProgressStage.PowerRestored
                : BuildingProgressStage.NoPower;
            _loadingScreen.SetBackgroundStage(stage);
        }

        SaveManager.RequestLoadFromSlot(DefaultSaveSlot);
        BeginGameTransition();
    }

    /// <summary>
    /// Black-fade transition: fade to black, show the loading screen behind it,
    /// then fade back in so the player sees the bar already at zero.
    /// </summary>
    private void BeginGameTransition()
    {
        if (_inputLocked) return;
        _inputLocked = true;

        // Block all pointer input on the canvas for the whole transition
        // (camera push + fades): no more hovers or clicks on menu buttons.
        if (_canvasRaycaster != null) _canvasRaycaster.enabled = false;

        // Cinematic boom: underscores that the menu action took effect.
        if (_transitionClip != null && AudioManager.Instance != null)
            AudioManager.Instance.PlaySFX(_transitionClip, _transitionVolume);

        // The loading screen takes over: menu music fades to silence while the
        // bar fills, so the gameplay scene starts from a clean soundscape
        // (GameManager.SetPause → PlayGameMusic starts Explore_Main from zero).
        MusicDirector.FadeOutForLoadingScreen(caller: "MainMenuController.BeginGameTransition");

        // The camera leans forward into the scene; the black fade covers the end of the push.
        if (_cameraDolly != null) _cameraDolly.BeginLoadingPush();

        StartCoroutine(GameTransitionRoutine());
    }

    private IEnumerator GameTransitionRoutine()
    {
        if (ScreenFader.Instance != null)
            yield return ScreenFader.Instance.FadeIn(_transitionFadeSeconds);

        if (_menuRoot != null) _menuRoot.SetActive(false);
        if (_settingsPanel != null) _settingsPanel.SetActive(false);

        if (_loadingScreen == null)
        {
            Debug.LogWarning("MainMenuController: Loading screen is not assigned, loading scene directly.", this);
            SceneManager.LoadScene(GameplaySceneName);
            yield break;
        }

        _loadingScreen.BeginLoading();
        if (ScreenFader.Instance != null) ScreenFader.Instance.FadeOut();
    }

    [Header("Achievements")]
    [Tooltip("Full-screen achievements panel (same canvas). Shown by the Achievements button.")]
    [SerializeField] private AchievementsScreenUI _achievementsScreen;

    /// <summary>Opens the achievements screen (wired to Btn_Achievements onClick).</summary>
    public void OnAchievements()
    {
        if (_inputLocked) return;

        if (_achievementsScreen == null)
        {
            Debug.LogWarning("MainMenuController: Achievements screen is not assigned.", this);
            return;
        }

        _achievementsScreen.Open();
    }

    /// <summary>Opens the settings panel and hides the main menu block.</summary>
    public void OnSettings()
    {
        if (_inputLocked) return;

        if (_settingsPanel == null)
        {
            Debug.LogWarning("MainMenuController: Settings panel is not assigned.", this);
            return;
        }

        _settingsPanel.SetActive(true);
        if (_menuRoot != null) _menuRoot.SetActive(false);
    }

    /// <summary>Closes the settings panel and shows the main menu block again.</summary>
    public void OnSettingsClosed()
    {
        if (_inputLocked) return;

        if (_settingsPanel != null) _settingsPanel.SetActive(false);
        if (_menuRoot != null) _menuRoot.SetActive(true);
    }

    /// <summary>
    /// Quits the application — but not immediately: the camera retreats out of
    /// the scene (the reverse of its entry move) under a matching fade to
    /// black, and the app closes once the screen is fully black.
    /// </summary>
    public void OnExit()
    {
        if (_inputLocked) return;
        _inputLocked = true;

        // Block all pointer input for the whole exit sequence.
        if (_canvasRaycaster != null) _canvasRaycaster.enabled = false;

        StartCoroutine(ExitRoutine());
    }

    [Header("Exit")]
    [Tooltip("Fade-to-black duration for the exit sequence. Shorter than the retreat: the screen must go dark before the camera finishes its slow retreat, hiding the unfinished scene parts.")]
    [SerializeField, Min(0.1f)] private float _exitFadeSeconds = 2f;

    private IEnumerator ExitRoutine()
    {
        // Fast fade first: the screen is fully black long before the retreat ends,
        // so the camera never exposes the unfinished parts of the scene.
        float retreatSeconds = _cameraDolly != null ? _cameraDolly.ExitRetreatDurationSeconds : _exitFadeSeconds;
        if (_cameraDolly != null) _cameraDolly.BeginExitRetreat();

        if (ScreenFader.Instance != null)
            yield return ScreenFader.Instance.FadeIn(_exitFadeSeconds);

        // Hold black until the slow retreat fully completes, then close.
        float remaining = retreatSeconds - _exitFadeSeconds;
        if (remaining > 0f)
            yield return new WaitForSecondsRealtime(remaining);

#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
