using UnityEngine;

/// <summary>
/// Marks a collider as a surface the player can never stand on (leaning
/// wardrobes, tilted panels). FPSController detects contact with it via a
/// downward probe: the player is not treated as grounded there, the jump is
/// blocked, and gravity pulls them off the slope down to the floor.
/// Attach to the GameObject that carries the offending Collider.
/// </summary>
public class NoStandSurface : MonoBehaviour
{
    private void Reset()
    {
        // The component is only meaningful on an object with a collider.
        if (GetComponent<Collider>() == null)
            Debug.LogWarning($"[NoStandSurface] '{name}' has no Collider — the marker will do nothing.", this);
    }
}
