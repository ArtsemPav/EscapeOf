using UnityEngine;

/// <summary>
/// Reveals hidden wall signs while the helmet is worn (HelmetGag easter egg).
/// Mirror of HornSoundRevealer but driven by HelmetGag.IsWorn instead of the horn sound —
/// the signs fade in while the helmet sits on the head and fade out after it falls off,
/// ignoring the flashlight cone (HiddenWallSign.SetForcedVisible).
/// </summary>
public class HelmetWornRevealer : MonoBehaviour
{
    private const float MaxVisibility = 1f;

    [Header("References")]
    [Tooltip("Helmet gag whose IsWorn state drives visibility.")]
    [SerializeField] private HelmetGag _helmet;

    [Tooltip("Hidden signs revealed while the helmet is worn.")]
    [SerializeField] private HiddenWallSign[] _signs = System.Array.Empty<HiddenWallSign>();

    [Tooltip("Optional horn interaction sharing the same signs. While the horn is ringing it owns " +
             "the signs and this revealer steps aside — two writers would fight per frame (flicker).")]
    [SerializeField] private BellRingInteraction _yieldToHorn;

    [Header("Fade")]
    [Tooltip("Fade speed in visibility units per second when the helmet is put on / falls off.")]
    [SerializeField] [Min(0.1f)] private float _fadeSpeed = 2f;

    private float _amount;

    private void Update()
    {
        bool isWorn = _helmet != null && _helmet.IsWorn;

        // The horn is ringing at the same signs — let it drive visibility this frame.
        if (_yieldToHorn != null && _yieldToHorn.IsRinging) return;

        _amount = Mathf.MoveTowards(_amount, isWorn ? MaxVisibility : 0f, _fadeSpeed * Time.deltaTime);

        // Fully hidden and nothing wearing — nothing to push to the signs.
        if (_amount <= 0f && !isWorn) return;

        foreach (HiddenWallSign sign in _signs)
        {
            if (sign != null) sign.SetForcedVisible(_amount);
        }
    }
}
