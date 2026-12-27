using UnityEngine;

// The trigger volume is wider than the green visual surface and tall enough
// to detect the player's CharacterController reliably.
[RequireComponent(typeof(BoxCollider))]
public sealed class ExitZone : MonoBehaviour
{
    private BoxCollider volume;

    private void Awake() => volume = GetComponent<BoxCollider>();

    public bool ContainsPlayer(PlayerHealth player)
    {
        if (volume == null || player == null || !player.IsAlive) return false;
        CharacterController body = player.GetComponent<CharacterController>();
        return volume.bounds.Contains(body != null ? body.bounds.center : player.transform.position);
    }
}
