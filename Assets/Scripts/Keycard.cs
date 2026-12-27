using UnityEngine;

[RequireComponent(typeof(BoxCollider))]
public sealed class Keycard : MonoBehaviour
{
    [SerializeField] private Transform visual;
    private BoxCollider pickupArea;
    private Vector3 visualStart;
    public bool Collected { get; private set; }

    private void Awake()
    {
        pickupArea = GetComponent<BoxCollider>();
        if (visual != null) visualStart = visual.localPosition;
    }

    private void Update()
    {
        if (Collected || visual == null || Time.timeScale <= 0f) return;
        visual.Rotate(0f, 40f * Time.deltaTime, 0f, Space.Self);
        visual.localPosition = visualStart + Vector3.up * (Mathf.Sin(Time.time * 2f) * .10f);
    }

    public bool TryCollect(PlayerHealth player)
    {
        if (Collected || pickupArea == null || player == null || !player.IsAlive) return false;
        CharacterController body = player.GetComponent<CharacterController>();
        Vector3 position = body != null ? body.bounds.center : player.transform.position;
        if (!pickupArea.bounds.Contains(position)) return false;

        Collected = true;
        pickupArea.enabled = false;
        if (visual != null) visual.gameObject.SetActive(false);
        return true;
    }
}
