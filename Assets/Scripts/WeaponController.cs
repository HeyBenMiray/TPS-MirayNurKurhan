using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Resolve the shot after the camera and the animated weapon have moved.
[DefaultExecutionOrder(200)]
public sealed class WeaponController : MonoBehaviour
{
    [Header("Weapon")]
    [SerializeField, Min(0.05f)] private float fireRate = 0.25f;
    [SerializeField, Min(1f)] private float range = 60f;
    [SerializeField, Min(0f)] private float pistolDamage = 1f;
    [SerializeField, Min(0f)] private float rifleDamage = 2f;
    [SerializeField] private LayerMask hitMask = Physics.DefaultRaycastLayers;
    [Header("Hitscan visual")]
    [SerializeField] private ParticleSystem pistolMuzzle;
    [SerializeField] private ParticleSystem rifleMuzzle;
    [SerializeField] private Material bulletMaterial;
    [SerializeField, Min(1f)] private float bulletSpeed = 42f;
    [Header("Ammo")]
    [SerializeField, Min(1)] private int magazineSize = 12;
    [SerializeField, Min(0)] private int reserveAmmo = 48;

    public int CurrentAmmo { get; private set; }
    public int ReserveAmmo => reserveAmmo;
    public event Action<int, int> AmmoChanged;

    private PlayerMovement movement;
    private WeaponChange weapons;
    private CharacterController body;
    private Animator anim;
    private float nextShotTime;
    private InputAction fire, reload;
    private bool requested;
    private readonly RaycastHit[] hits = new RaycastHit[32];
    private readonly Collider[] overlaps = new Collider[8];
    private int coverMask;
    private readonly List<Bullet> bullets = new List<Bullet>();

    private sealed class Bullet
    {
        public Transform visual;
        public Vector3 origin, direction;
        public float travelled, limit;
    }

    private void Start()
    {
        movement = GetComponent<PlayerMovement>();
        weapons = GetComponent<WeaponChange>();
        body = GetComponent<CharacterController>();
        coverMask = LayerMask.GetMask("Environment", "Ground");
        anim = GetComponentInChildren<Animator>();
        CurrentAmmo = magazineSize;
        var actions = GetComponent<Player>().playerControls;
        fire = actions.FindAction("Character/Fire", true);
        reload = actions.FindAction("Character/Reload", true);
        AmmoChanged?.Invoke(CurrentAmmo, reserveAmmo);
    }

    private void Update()
    {
        if (Time.timeScale <= 0f) return;
        if (reload.WasPressedThisFrame()) Reload();
        bool pressed = fire.WasPressedThisFrame();
        requested = pressed && CurrentAmmo > 0 && Time.time >= nextShotTime;
    }

    private void LateUpdate()
    {
        if (Time.timeScale <= 0f)
        {
            requested = false;
            ClearBullets();
            return;
        }

        if (!requested && bullets.Count == 0) return;
        Physics.SyncTransforms();
        for (int i = bullets.Count - 1; i >= 0; i--)
        {
            if (!Advance(bullets[i], bulletSpeed * Time.deltaTime)) continue;
            FinishShot(bullets[i]);
            bullets.RemoveAt(i);

        }

        if (requested && Time.timeScale > 0f) Shoot();
        requested = false;
    }

    public void Reload()
    {
        if (Time.timeScale <= 0f || CurrentAmmo >= magazineSize || reserveAmmo <= 0) return;
        int loaded = Mathf.Min(magazineSize - CurrentAmmo, reserveAmmo);
        CurrentAmmo += loaded;
        reserveAmmo -= loaded;
        AmmoChanged?.Invoke(CurrentAmmo, reserveAmmo);
    }

    private void Shoot()
    {
        ParticleSystem muzzle = weapons.IsRifle ? rifleMuzzle : pistolMuzzle;
        Transform gun = weapons.CurrentWeaponTransform;
        if (gun == null || !movement.TryGetAimPoint(out Vector3 target)) return;
        // Barrel coordinates in the local space of the two weapon models.
        Vector3 tip = weapons.IsRifle ? new Vector3(-0.000012f, 0.00251f, 0.321448f)
                                    : new Vector3(0.000212f, 0.04141f, 0.176912f);
        Vector3 origin = gun.TransformPoint(tip);
        Vector3 path = target - origin;
        // For open sky, converge on the center ray at the weapon's range.
        if (path.sqrMagnitude > range * range)
        {
            Ray center = SimpleTPSCamera.AimRay(Camera.main);
            Vector3 perpendicular = Vector3.ProjectOnPlane(center.origin - origin, center.direction);
            path = perpendicular + center.direction * Mathf.Sqrt(Mathf.Max(0f, range * range - perpendicular.sqrMagnitude));
        }
        if (path.sqrMagnitude < 0.000001f) return;

        CurrentAmmo--;
        nextShotTime = Time.time + fireRate;
        AmmoChanged?.Invoke(CurrentAmmo, reserveAmmo);
        if (anim != null) anim.SetTrigger("Fire");

        // Prevent a barrel poking through thin cover from shooting through it.
        Vector3 barrel = origin - body.bounds.center;
        if (Physics.Raycast(body.bounds.center, barrel.normalized, barrel.magnitude,
                coverMask, QueryTriggerInteraction.Ignore)) return;

        if (muzzle != null && muzzle.gameObject.activeInHierarchy)
        {
            muzzle.transform.SetPositionAndRotation(origin, Quaternion.LookRotation(path));
            muzzle.Play(true);
        }
        // Hitscan: resolve the closest solid hit and damage in this frame.
        // The moving red round is only a visual travelling to that endpoint.
        Vector3 direction = path.normalized;
        float shotDistance = range;
        IDamageable damageable = null;
        if (FirstHit(origin, direction, range, out RaycastHit hit))
        {
            shotDistance = hit.distance;
            damageable = hit.collider.GetComponentInParent<IDamageable>();
        }

        // A ray beginning inside a solid collider cannot detect that collider.
        int count = Physics.OverlapSphereNonAlloc(origin, .025f, overlaps, hitMask, QueryTriggerInteraction.Ignore);
        Collider closest = null;
        float closestDistance = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            Collider overlap = overlaps[i];
            if (overlap.transform.IsChildOf(transform)) continue;
            float distance = (overlap.ClosestPoint(origin) - origin).sqrMagnitude;
            if (distance >= closestDistance) continue;
            closest = overlap;
            closestDistance = distance;
        }
        if (closest != null)
        {
            shotDistance = 0f;
            damageable = closest.GetComponentInParent<IDamageable>();
        }
        damageable?.TakeDamage(weapons.IsRifle ? rifleDamage : pistolDamage);
        if (shotDistance <= .001f) return;

        GameObject cylinder = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        cylinder.name = "Round";
        Collider solid = cylinder.GetComponent<Collider>();
        solid.enabled = false;
        Destroy(solid);
        Renderer renderer = cylinder.GetComponent<Renderer>();
        renderer.sharedMaterial = DamageFlash.VisibleRed(bulletMaterial);
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var trail = new GameObject("Round trail").AddComponent<TrailRenderer>();
        trail.transform.SetParent(cylinder.transform, false);
        trail.sharedMaterial = renderer.sharedMaterial;
        trail.time = 0.12f;
        trail.startWidth = 0.038f;
        trail.endWidth = 0.005f;
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        cylinder.transform.position = origin;
        trail.Clear();
        trail.AddPosition(origin);
        Bullet round = new Bullet
        {
            origin = origin,
            direction = direction,
            limit = shotDistance,
            visual = cylinder.transform
        };
        round.visual.rotation = Quaternion.FromToRotation(Vector3.up, round.direction);
        // Start the cosmetic round a short distance beyond the barrel.
        if (Advance(round, 0.4f)) FinishShot(round);
        else bullets.Add(round);
    }

    private static void FinishShot(Bullet round)
    {
        var trail = round.visual.GetComponentInChildren<TrailRenderer>();
        trail.emitting = false;
        trail.transform.SetParent(null, true);
        Destroy(trail.gameObject, trail.time + 0.02f);
        Destroy(round.visual.gameObject);
    }

    private bool Advance(Bullet round, float distance)
    {
        round.travelled = Mathf.Min(round.limit, round.travelled + distance);
        DrawSegment(round, round.travelled);
        if (round.travelled < round.limit) return false;
        round.visual.GetComponentInChildren<TrailRenderer>().AddPosition(round.origin + round.direction * round.limit);
        return true;
    }

    private bool FirstHit(Vector3 start, Vector3 direction, float distance, out RaycastHit nearest)
    {
        nearest = default;
        if (distance <= 0f) return false;
        // Use a straight ray along the visible round's path, without random spread.
        int count = Physics.RaycastNonAlloc(start, direction, hits, distance, hitMask, QueryTriggerInteraction.Ignore);
        float best = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            if (hits[i].distance >= best || hits[i].collider.transform.IsChildOf(transform)) continue;
            nearest = hits[i];
            best = nearest.distance;
        }
        return best < float.PositiveInfinity;
    }

    private static void DrawSegment(Bullet round, float front)
    {
        float length = Mathf.Min(front, 0.55f);
        round.visual.localScale = new Vector3(0.05f, length * 0.5f, 0.05f);
        round.visual.position = round.origin + round.direction * (front - length * 0.5f);
    }

    private void ClearBullets()
    {
        foreach (Bullet round in bullets)
            if (round.visual != null) Destroy(round.visual.gameObject);
        bullets.Clear();
    }

    private void OnDisable()
    {
        requested = false;
        ClearBullets();
    }
}




