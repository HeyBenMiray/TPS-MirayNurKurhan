using UnityEngine;

public class Player : MonoBehaviour
{
    public PlayerControls playerControls { get; private set; }

    private void Awake() => playerControls = new PlayerControls();
    private void OnEnable() => playerControls.Enable();
    private void OnDisable() => playerControls?.Disable();
    private void OnDestroy() => playerControls?.Dispose();
}
