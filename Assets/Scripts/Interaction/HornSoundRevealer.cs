using UnityEngine;

/// <summary>
/// Reveals hidden wall signs while the horn sound is playing.
/// Attach to the horn object and assign the rune objects in the inspector.
/// Uses HiddenWallSign.SetForcedVisible, so the signs fade in while the sound
/// plays and fade out after it finishes, ignoring the flashlight cone.
/// </summary>
public class HornSoundRevealer : MonoBehaviour
{
    private const float MaxVisibility = 1f;

    [Header("References")]
    [Tooltip("Bell/horn interaction whose IsRinging state drives visibility.")]
    [SerializeField] private BellRingInteraction _horn;

    [Tooltip("Hidden signs revealed while the horn is ringing.")]
    [SerializeField] private HiddenWallSign[] _signs = System.Array.Empty<HiddenWallSign>();

    [Header("Fade")]
    [Tooltip("Fade speed in visibility units per second when the horn starts/stops.")]
    [SerializeField] [Min(0.1f)] private float _fadeSpeed = 2f;

    private float _amount;

    private void Update()
    {
        bool isRinging = _horn != null && _horn.IsRinging;
        _amount = Mathf.MoveTowards(_amount, isRinging ? MaxVisibility : 0f, _fadeSpeed * Time.deltaTime);

        // Fully hidden and nothing playing — nothing to push to the signs.
        if (_amount <= 0f && !isRinging) return;

        foreach (HiddenWallSign sign in _signs)
        {
            if (sign != null) sign.SetForcedVisible(_amount);
        }
    }
}
