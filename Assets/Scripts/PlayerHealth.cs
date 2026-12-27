using System;
using UnityEngine;

public sealed class PlayerHealth : MonoBehaviour, IDamageable
{
    [SerializeField, Min(1f)] private float maxHealth = 100f;
    public float MaxHealth => maxHealth;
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

    private void OnEnable() => flash = new DamageFlash(GetComponentsInChildren<SkinnedMeshRenderer>(true), flashMaterial);

    private void Update() => flash.Tick();
    private void OnDisable() => flash?.Restore();

    public void TakeDamage(float amount)
    {
        if (!IsAlive || amount <= 0f) return;
        CurrentHealth = Mathf.Max(0f, CurrentHealth - amount);
        flash.Show();
        HealthChanged?.Invoke(CurrentHealth, maxHealth);
        if (CurrentHealth <= 0f) Died?.Invoke();
    }

    public void Heal(float amount)
    {
        if (!IsAlive || amount <= 0f) return;
        CurrentHealth = Mathf.Min(maxHealth, CurrentHealth + amount);
        HealthChanged?.Invoke(CurrentHealth, maxHealth);
    }
}
