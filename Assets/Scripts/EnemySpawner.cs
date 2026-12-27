using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public sealed class EnemySpawner : MonoBehaviour
{
    [Serializable]
    public class SpawnEntry
    {
        public EnemyAI prefab;
        public Transform point;
    }

    [SerializeField] private SpawnEntry[] schedule;
    [SerializeField, Range(1, 2)] private int maxAlive = 2;
    [SerializeField, Min(0f)] private float respawnDelay = 3f;
    [SerializeField, Min(0f)] private float initialSpacing = 5f;
    [SerializeField, Min(0f)] private float minSpawnSpacing = 3f;

    private sealed class Slot
    {
        public EnemyHealth enemy;
        public float readyAt;
        public bool hasSpawned;
        public Action onDeath;
    }

    private PlayerHealth player;
    private Slot[] slots;
    private int spawnCount;
    private float nextGlobalSpawnTime;
    private readonly List<SpawnEntry> candidates = new List<SpawnEntry>();
    public event Action<EnemyHealth> EnemySpawned;

    public bool Tick(float elapsed)
    {
        if (schedule == null || schedule.Length == 0) return false;
        if (player == null) player = FindFirstObjectByType<PlayerHealth>();
        if (player == null || !player.IsAlive) return true;

        if (slots == null)
        {
            slots = new Slot[Mathf.Clamp(maxAlive, 1, 2)];
            for (int i = 0; i < slots.Length; i++)
                slots[i] = new Slot { readyAt = Time.time + i * initialSpacing };
        }

        foreach (Slot slot in slots)
        {
            if (slot.enemy != null && slot.enemy.IsAlive) continue;
            if (Time.time < slot.readyAt || Time.time < nextGlobalSpawnTime) continue;

            // Each slot is released independently on death. It cannot contain
            // two enemies, so even simultaneous deaths respect the alive cap.
            if (TrySpawn(slot))
            {
                nextGlobalSpawnTime = Time.time + minSpawnSpacing;
                break; // Never spawn a pair in the same frame.
            }
            slot.readyAt = Time.time + 0.25f;
        }
        return true;
    }

    private bool TrySpawn(Slot slot)
    {
        Vector3 playerPosition = player.transform.position;
        float preferredDepth = slot.hasSpawned ? 15f : 8f;
        candidates.Clear();
        foreach (SpawnEntry entry in schedule)
            if (entry != null && entry.prefab != null && entry.point != null)
                candidates.Add(entry);

        // New enemies normally come from further towards the exit, not next
        // to the player. Near the exit, a sufficiently distant side/rear point
        // can be used if the remaining corridor is too short.
        float Score(SpawnEntry entry)
        {
            Vector3 delta = entry.point.position - playerPosition;
            return Mathf.Abs(delta.z - preferredDepth) + Mathf.Abs(delta.x) * .15f
                + (delta.z < 1f ? 40f : 0f);
        }
        candidates.Sort((a, b) => Score(a).CompareTo(Score(b)));

        foreach (SpawnEntry entry in candidates)
        {
            if (!NavMesh.SamplePosition(entry.point.position, out NavMeshHit hit, 1.2f, NavMesh.AllAreas))
                continue;
            Vector3 delta = hit.position - playerPosition;
            delta.y = 0f;
            if (delta.sqrMagnitude < 25f) continue;

            bool occupied = false;
            foreach (Slot other in slots)
            {
                if (other.enemy == null || !other.enemy.IsAlive) continue;
                Vector3 separation = other.enemy.transform.position - hit.position;
                separation.y = 0f;
                if (separation.sqrMagnitude < 2.5f * 2.5f)
                {
                    occupied = true;
                    break;
                }
            }
            if (occupied) continue;

            Physics.SyncTransforms();
            if (Physics.CheckSphere(hit.position + Vector3.up * .4f, .4f,
                LayerMask.GetMask("Default", "Enemy", "Player"), QueryTriggerInteraction.Ignore)) continue;

            EnemyAI enemy = Instantiate(entry.prefab, hit.position + Vector3.up * .65f, entry.point.rotation);
            if (!enemy.SnapToNavMesh())
            {
                Destroy(enemy.gameObject);
                continue;
            }
            EnemyHealth health = enemy.GetComponent<EnemyHealth>();
            enemy.name = entry.prefab.name + " " + (++spawnCount);
            slot.enemy = health;
            slot.hasSpawned = true;
            slot.onDeath = () =>
            {
                health.Died -= slot.onDeath;
                slot.enemy = null;
                slot.onDeath = null;
                slot.readyAt = Time.time + respawnDelay;
            };
            health.Died += slot.onDeath;
            enemy.Alert();
            EnemySpawned?.Invoke(health);
            return true;
        }
        return false;
    }

    private void OnDestroy()
    {
        if (slots == null) return;
        foreach (Slot slot in slots)
            if (slot.enemy != null && slot.onDeath != null)
                slot.enemy.Died -= slot.onDeath;
    }
}


