using UnityEngine;
using UnityEngine.InputSystem;

[DefaultExecutionOrder(-50)]
[RequireComponent(typeof(Camera))]
public class SimpleTPSCamera : MonoBehaviour
{
    [SerializeField] private Transform player;
    [Tooltip("Shoulder offset, pivot height, and camera distance behind the pivot.")]
    [SerializeField] private Vector3 offset = new Vector3(0.54f, 0.79f, -3.15f);
    [SerializeField] private float smooth = 10f;
    [SerializeField] private float mouseSensitivity = 0.08f;
    [SerializeField] private Vector2 pitchBounds = new Vector2(-40f, 84f);
    [SerializeField] private Vector2 xBounds = new Vector2(-9, 9);
    [SerializeField] private Vector2 zBounds = new Vector2(-9, 9);

    private InputAction lookAction;
    private float yaw;
    private float pitch = 9f;
    private float distance;
    private Camera view;
    private Renderer[] body;
    private bool hidden;
    public Vector3 PlanarForward => Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
    public Vector3 PlanarRight => Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
    private readonly RaycastHit[] hits = new RaycastHit[32];
    private int sceneryMask;
    private Vector2 aimPixels;
    public Vector2 AimViewport => new Vector2(0.5f + aimPixels.x / Mathf.Max(1, view.pixelWidth),
        0.5f + aimPixels.y / Mathf.Max(1, view.pixelHeight));

    public static Ray AimRay(Camera cam)
    {
        return cam.ViewportPointToRay(cam.TryGetComponent(out SimpleTPSCamera orbit)
            ? orbit.AimViewport : new Vector2(0.5f, 0.5f));
    }

    private void Awake()
    {
        if (player == null) return;
        yaw = player.eulerAngles.y;
        distance = offset.magnitude;
    }

    private void OnEnable()
    {
        view = GetComponent<Camera>();
        sceneryMask = LayerMask.GetMask("Ground", "Environment");
        if (player == null) return;
        body = player.GetComponentsInChildren<Renderer>(true);
    }

    private void Start()
    {
        Player controller = player != null ? player.GetComponent<Player>() : null;
        if (controller != null)
            lookAction = controller.playerControls.FindAction("Character/Look", true);
    }

    private void Update()
    {
        if (player == null) return;
        if (Time.timeScale > 0f && lookAction != null && Cursor.lockState == CursorLockMode.Locked)
        {
            float half = Mathf.Min(view.pixelWidth, view.pixelHeight) * 0.085f;
            Vector2 delta = lookAction.ReadValue<Vector2>();
            Vector2 next = aimPixels + delta * 0.7f;
            Vector2 clamped = new Vector2(Mathf.Clamp(next.x, -half, half), Mathf.Clamp(next.y, -half, half));
            // Only the portion outside the free-aim square turns the camera.
            Vector2 turn = (next - clamped) * (mouseSensitivity / 0.7f);
            aimPixels = clamped;
            yaw += turn.x;
            pitch = Mathf.Clamp(pitch - turn.y, pitchBounds.x, pitchBounds.y);
        }

    }

    private void LateUpdate()
    {
        if (player == null) return;
        Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
        Vector3 pivot = player.position + Vector3.up * offset.y;
        float shoulder = offset.x * (1f - Mathf.InverseLerp(40f, 82f, pitch));
        Vector3 arm = rotation * new Vector3(shoulder, 0f, offset.z);
        Vector3 direction = arm.normalized;

        // The whole near plane must clear the wall, including its corners.
        float near = view.nearClipPlane;
        float halfHeight = near * Mathf.Tan(view.fieldOfView * 0.5f * Mathf.Deg2Rad);
        float radius = Mathf.Max(0.14f, Mathf.Sqrt(near * near + halfHeight * halfHeight * (1f + view.aspect * view.aspect)));
        float limit = arm.magnitude;
        limit = LimitAxis(limit, pivot.x, direction.x, xBounds);
        limit = LimitAxis(limit, pivot.z, direction.z, zBounds);

        // A sphere cast can miss a wall already touching the starting sphere.
        if (Physics.Raycast(pivot, direction, out RaycastHit wall, limit + radius,
                sceneryMask, QueryTriggerInteraction.Ignore))
            limit = Mathf.Min(limit, Mathf.Max(0f, wall.distance - radius - 0.025f));

        int count = Physics.SphereCastNonAlloc(pivot, radius, direction, hits, limit,
            sceneryMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            if (hits[i].collider.transform.IsChildOf(player)) continue;
            limit = Mathf.Min(limit, Mathf.Max(0f, hits[i].distance - 0.025f));
        }

        // Only ease outward. Interpolating world positions cuts through corners.
        distance = Mathf.Min(limit, Mathf.Lerp(distance, limit, 1f - Mathf.Exp(-smooth * Time.deltaTime)));
        transform.SetPositionAndRotation(pivot + direction * distance, rotation);
        HideBody(hidden ? distance < 0.48f : distance < 0.32f);
    }

    private static float LimitAxis(float limit, float start, float dir, Vector2 bounds)
    {
        if (Mathf.Abs(dir) < 0.0001f) return limit;
        float edge = dir > 0f ? bounds.y : bounds.x;
        return Mathf.Clamp((edge - start) / dir, 0f, limit);
    }

    private void HideBody(bool value)
    {
        if (body == null || hidden == value) return;
        hidden = value;
        foreach (Renderer part in body)
            if (part != null) part.forceRenderingOff = value;
    }

    private void OnDisable() => HideBody(false);
}



