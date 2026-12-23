using UnityEngine;

/// <summary>
/// Releases a kinematic Rigidbody so the object starts falling under gravity.
/// Wired into a DelayedActionSequence / UnityEvent (Rigidbody.enabled cannot be
/// called from a persistent event, and BoxFallTrigger only fires from a trigger
/// zone). The falling prop should also carry ImpactSoundEmitter (impact sound on
/// landing) and RigidbodyStateSaver (landed pose survives save/load).
/// </summary>
public class ReleaseRigidBody : MonoBehaviour
{
    [Tooltip("Rigidbody to release. If empty — the Rigidbody on this GameObject.")]
    [SerializeField] private Rigidbody _body;

    private void Awake()
    {
        if (_body == null)
            _body = GetComponent<Rigidbody>();
    }

    /// <summary>Turns gravity on and un-kinemats the body so it starts falling. Safe to call repeatedly.</summary>
    public void Release()
    {
        if (_body == null) return;
        _body.useGravity = true;
        _body.isKinematic = false;
    }
}
