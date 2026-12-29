using UnityEngine;

/// <summary>
/// Central ScriptableObject holding the sounds played when a puzzle rejects
/// the player's action (e.g. a wrong item dragged onto a puzzle device).
/// Assigned once on the <see cref="PuzzleInventoryBar"/> — swapping the clips
/// here updates every puzzle without touching each puzzle object.
/// Create via right-click → Create → Game → Error Sound Set.
/// </summary>
[CreateAssetMenu(fileName = "ErrorSoundSet", menuName = "Game/Error Sound Set")]
public class ErrorSoundSet : ScriptableObject
{
    [Header("Wrong Item")]
    [Tooltip("Sound played when a puzzle handler rejects the dragged item or a slot swap fails.")]
    public AudioClip wrongItemSound;

    [Tooltip("Base volume multiplier applied when the sound plays (0..1).")]
    [Range(0f, 1f)] public float wrongItemVolume = 1f;
}
