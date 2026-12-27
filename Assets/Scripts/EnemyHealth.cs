using System;
using UnityEngine;

public sealed class EnemyHealth : MonoBehaviour, IDamageable
{
    [SerializeField, Min(1f)] private float maxHealth = 60f;
    public float CurrentHealth { get; private set; }
    public bool IsAlive => CurrentHealth > 0f;
    public event Action<float, float> HealthChanged;
    public event Action Died;

    [SerializeField] private Material flashMaterial;
    private DamageFlash flash;

    private void Awake()
    {
        CurrentHealth = maxHealth;
    }

    private void OnEnable() => flash = new DamageFlash(GetComponentsInChildren<MeshRenderer>(true), flashMaterial);

    private void Update()
    {
        flash.Tick();
        if (!IsAlive && !flash.Active) Destroy(gameObject);
    }

    private void OnDisable() => flash?.Restore();

    public void TakeDamage(float amount)
    {
        if (!IsAlive || amount <= 0f) return;
        CurrentHealth = Mathf.Max(0f, CurrentHealth - amount);
        flash.Show();
        HealthChanged?.Invoke(CurrentHealth, maxHealth);
        if (CurrentHealth <= 0f)
        {
            // Show the final flash without leaving an active target.
            if (TryGetComponent(out Collider body)) body.enabled = false;
            if (TryGetComponent(out EnemyAI ai)) ai.enabled = false;
            if (TryGetComponent(out UnityEngine.AI.NavMeshAgent agent)) agent.enabled = false;
            Died?.Invoke();
        }
    }
}
