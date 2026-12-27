using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshAgent), typeof(CapsuleCollider), typeof(EnemyHealth))]
public sealed class EnemyAI : MonoBehaviour
{
    [Header("Detection and attack")]
    [SerializeField, Min(0.5f)] private float detectionRange = 18f;
    [SerializeField, Min(0.5f)] private float attackRange = 4f;
    [SerializeField, Min(0f)] private float attackDamage = 6f;
    [SerializeField, Min(0.1f)] private float attackCooldown = 1.5f;
    [SerializeField, Min(0.01f)] private float tracerDuration = 0.2f;
    [SerializeField] private Material laserMaterial;

    [Header("Movement")]
    [SerializeField, Min(0.1f)] private float moveSpeed = 1.6f;
    [SerializeField, Min(0.5f)] private float patrolRadius = 4f;

    private NavMeshAgent agent;
    private CapsuleCollider capsule;
    private EnemyHealth health;
    private PlayerHealth player;
    private CharacterController playerBody;
    private Vector3 homePosition;
    private float verticalSpeed;
    private int floorMask;
    private float nextAttackTime;
    private float nextPathTime;
    private bool chasing;
    private bool alerted;
    private float flankSign;
    private float nextCombatPathTime;
    private float nextStrafeTurnTime;
    private bool movingInCombat;
    private LineRenderer tracer;
    private LineRenderer core;
    private float tracerHideTime;

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        capsule = GetComponent<CapsuleCollider>();
        health = GetComponent<EnemyHealth>();
        agent.enabled = false;
        agent.speed = moveSpeed;
        agent.stoppingDistance = 0.2f;
        agent.baseOffset = 0f;
        // The agent owns the path. Gravity positions the scaled capsule above it.
        agent.updatePosition = false;
        agent.updateRotation = false;
        flankSign = (GetInstanceID() & 1) == 0 ? 1f : -1f;
        agent.avoidancePriority = Random.Range(25, 75);
        floorMask = LayerMask.GetMask("Ground", "Environment");
        tracer = MakeBeam("Laser", new Color(0.03f, 0.65f, 1f));
        core = MakeBeam("Laser core", new Color(0.4f, 0.9f, 1f));
    }

    private LineRenderer MakeBeam(string label, Color tint)
    {
        var line = new GameObject(label).AddComponent<LineRenderer>();
        line.transform.SetParent(transform, false);
        line.enabled = false;
        line.useWorldSpace = true;
        line.positionCount = 2;
        line.numCapVertices = 4;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.sharedMaterial = DamageFlash.VisibleRed(laserMaterial);
        var properties = new MaterialPropertyBlock();
        properties.SetColor("_BaseColor", tint);
        line.SetPropertyBlock(properties);
        return line;
    }

    private void Start()
    {
        player = FindFirstObjectByType<PlayerHealth>();
        if (player != null) playerBody = player.GetComponent<CharacterController>();
    }

    public void Alert()
    {
        alerted = true;
        nextAttackTime = Time.time + 0.85f + Random.Range(0f, 0.4f);
    }

    private void Face(Vector3 direction)
    {
        direction.y = 0f;
        if (direction.sqrMagnitude > .0025f)
            transform.rotation = Quaternion.RotateTowards(transform.rotation,
                Quaternion.LookRotation(direction), 540f * Time.deltaTime);
    }

    public bool SnapToNavMesh(float distance = 4f)
    {
        Vector3 spawn = transform.position;
        Vector3 feet = spawn - Vector3.up * capsule.bounds.extents.y;
        if (!NavMesh.SamplePosition(feet, out NavMeshHit hit, distance, agent.areaMask)) return false;
        homePosition = hit.position;
        transform.position = hit.position;
        agent.enabled = true;
        if (!agent.isOnNavMesh) return false;
        agent.nextPosition = hit.position;
        transform.position = new Vector3(hit.position.x, spawn.y, hit.position.z);
        ApplyGravity(0f);
        return true;
    }

    private bool ApplyGravity(float dt)
    {
        Vector3 pathPoint = agent.nextPosition;
        float floorY = pathPoint.y;
        if (Physics.Raycast(pathPoint + Vector3.up * 0.35f, Vector3.down, out RaycastHit ground,
                1.5f, floorMask, QueryTriggerInteraction.Ignore))
            floorY = ground.point.y;

        float restingY = floorY + capsule.bounds.extents.y;
        verticalSpeed -= Mathf.Abs(Physics.gravity.y) * dt;
        float y = Mathf.Max(restingY, transform.position.y + verticalSpeed * dt);
        transform.position = new Vector3(pathPoint.x, y, pathPoint.z);
        if (y > restingY) return false;
        verticalSpeed = 0f;
        return true;
    }

    private void Update()
    {
        if (tracer.enabled)
        {
            float fade = Mathf.Clamp01((tracerHideTime - Time.time) / tracerDuration);
            tracer.widthMultiplier = 0.073f * Mathf.Sqrt(fade);
            core.widthMultiplier = 0.029f * Mathf.Sqrt(fade);
            if (fade <= 0f || Time.timeScale <= 0f) tracer.enabled = core.enabled = false;
        }
        if (Time.timeScale <= 0f || !health.IsAlive || !agent.enabled || !agent.isOnNavMesh) return;
        if (!ApplyGravity(Time.deltaTime) || player == null || !player.IsAlive || playerBody == null)
        {
            agent.isStopped = true;
            return;
        }

        Vector3 origin = capsule.bounds.center;
        Vector3 target = playerBody.bounds.center;
        Vector3 delta = target - origin;
        float distance = delta.magnitude;
        // Once alerted, keep pursuing even if the player briefly leaves range.
        if (!alerted && distance > detectionRange)
        {
            Patrol();
            Face(agent.desiredVelocity);
            return;
        }
        alerted = true;

        bool visible = Physics.Raycast(origin, delta.normalized, out RaycastHit hit, distance + .05f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
            hit.collider.GetComponentInParent<PlayerHealth>() == player;

        // Advance around occluding scenery. Keep moving at a firing distance,
        // rather than standing still or running directly on top of the player.
        if (!visible || distance > attackRange)
        {
            Chase(visible);
            Face(agent.desiredVelocity);
            return;
        }

        CombatMove(delta, distance);
        Face(delta);
        if (Time.time < nextAttackTime) return;
        nextAttackTime = Time.time + attackCooldown;
        tracer.SetPosition(0, origin);
        tracer.SetPosition(1, hit.point);
        Vector3 bias = Camera.main != null ? -Camera.main.transform.forward * 0.003f : Vector3.zero;
        core.SetPosition(0, origin + bias);
        core.SetPosition(1, hit.point + bias);
        tracer.widthMultiplier = 0.073f;
        core.widthMultiplier = 0.029f;
        tracer.enabled = core.enabled = true;
        tracerHideTime = Time.time + tracerDuration;
        player.TakeDamage(attackDamage);
    }

    private void OnDisable()
    {
        if (tracer != null) tracer.enabled = false;
        if (core != null) core.enabled = false;
    }

    private void CombatMove(Vector3 toPlayer, float distance)
    {
        // Strafe while firing, at a slower pace than the initial approach.
        // Keep a little space and change direction every couple of seconds.
        if (!movingInCombat)
        {
            movingInCombat = true;
            chasing = false;
            nextCombatPathTime = 0f;
            nextStrafeTurnTime = Time.time + Random.Range(1.4f, 2.3f);
        }
        agent.isStopped = false;
        agent.speed = moveSpeed * .65f;

        if (Time.time < nextCombatPathTime) return;
        nextCombatPathTime = Time.time + .55f;
        if (Time.time >= nextStrafeTurnTime)
        {
            flankSign *= -1f;
            nextStrafeTurnTime = Time.time + Random.Range(1.4f, 2.3f);
        }

        toPlayer.y = 0f;
        if (toPlayer.sqrMagnitude < .01f) return;
        Vector3 forward = toPlayer.normalized;
        Vector3 side = Vector3.Cross(Vector3.up, forward);
        float idealDistance = attackRange * .72f;
        float radial = Mathf.Clamp((distance - idealDistance) * .65f, -1.3f, 1.3f);
        Vector3 position = agent.nextPosition;

        // Prefer the selected side; if a wall blocks it, try the other side.
        Vector3 first = position + side * (flankSign * 1.9f) + forward * radial;
        if (TryCombatStep(first)) return;
        Vector3 second = position - side * (flankSign * 1.9f) + forward * radial;
        if (TryCombatStep(second))
        {
            flankSign *= -1f;
            return;
        }

        // A shorter forward/backward step keeps the enemy moving in tight
        // spaces without walking off the NavMesh or into the player.
        float fallback = distance > idealDistance ? .9f : -.9f;
        TryCombatStep(position + forward * fallback);
    }

    private bool TryCombatStep(Vector3 candidate)
    {
        if (!NavMesh.SamplePosition(candidate, out NavMeshHit goal, .65f, agent.areaMask)) return false;
        if ((goal.position - agent.nextPosition).sqrMagnitude < .25f) return false;
        if (Vector3.Distance(goal.position, player.transform.position) < 1.6f) return false;
        if (NavMesh.Raycast(agent.nextPosition, goal.position, out _, agent.areaMask)) return false;
        return agent.SetDestination(goal.position);
    }

    private void Chase(bool visible)
    {
        movingInCombat = false;
        agent.speed = moveSpeed;
        agent.isStopped = false;
        if (chasing && Time.time < nextPathTime) return;
        chasing = true;
        nextPathTime = Time.time + 0.22f;
        Vector3 target = player.transform.position;
        // Choose slightly separated approach lanes while in sight. When behind
        // cover, use the player's position so NavMesh finds the open route.
        Vector3 direction = target - transform.position;
        direction.y = 0f;
        if (visible && direction.sqrMagnitude > .1f)
        {
            Vector3 lateral = Vector3.Cross(Vector3.up, direction.normalized);
            target += lateral * (flankSign * 1.1f);
        }
        if (NavMesh.SamplePosition(target, out NavMeshHit goal, 2f, agent.areaMask))
            agent.SetDestination(goal.position);
    }

    private void Patrol()
    {
        movingInCombat = false;
        agent.speed = moveSpeed;
        if (chasing || agent.isStopped) agent.ResetPath();
        chasing = false;
        agent.isStopped = false;
        if (agent.pathPending || (agent.hasPath && agent.remainingDistance > agent.stoppingDistance + 0.2f)) return;
        Vector2 offset = Random.insideUnitCircle * patrolRadius;
        Vector3 candidate = homePosition + new Vector3(offset.x, 0f, offset.y);
        if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 1f, agent.areaMask))
            agent.SetDestination(hit.position);
    }
}



