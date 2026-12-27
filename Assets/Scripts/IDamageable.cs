using UnityEngine;

// Blend a short red tint with each original material instead of replacing it
// with an opaque, over-bright material.
internal sealed class DamageFlash
{
    private static Material fallback;
    public static Material VisibleRed(Material assigned)
    {
        if (assigned != null) return assigned;
        if (fallback == null)
        {
            fallback = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            fallback.SetColor("_BaseColor", new Color(1f, 0.02f, 0.01f));
        }
        return fallback;
    }

    private readonly Renderer[] parts;
    private readonly MaterialPropertyBlock[][] saved;
    private readonly MaterialPropertyBlock work = new MaterialPropertyBlock();
    private float until;
    public bool Active { get; private set; }

    public DamageFlash(Renderer[] renderers, Material material)
    {
        parts = renderers;
        saved = new MaterialPropertyBlock[parts.Length][];
    }

    public void Show()
    {
        until = Time.unscaledTime + 0.24f;
        if (Active) return;
        Active = true;
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i] == null) continue;
            Material[] materials = parts[i].sharedMaterials;
            saved[i] = new MaterialPropertyBlock[materials.Length];
            for (int j = 0; j < materials.Length; j++)
            {
                Material original = materials[j];
                if (original == null) continue;
                string property = original.HasProperty("_BaseColor") ? "_BaseColor" : "_Color";
                if (!original.HasProperty(property)) continue;
                var previous = new MaterialPropertyBlock();
                parts[i].GetPropertyBlock(previous, j);
                saved[i][j] = previous;
                parts[i].GetPropertyBlock(work, j);
                Color baseColor = work.HasColor(property) ? work.GetColor(property) : original.GetColor(property);
                Color tint = Color.Lerp(baseColor, new Color(1f, 0.07f, 0.05f, baseColor.a), 0.38f);
                work.SetColor(property, tint);
                parts[i].SetPropertyBlock(work, j);
                work.Clear();
            }
        }
    }

    public void Tick()
    {
        if (Active && Time.unscaledTime >= until) Restore();
    }

    public void Restore()
    {
        if (!Active) return;
        Active = false;
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i] == null || saved[i] == null) continue;
            for (int j = 0; j < saved[i].Length; j++)
                if (saved[i][j] != null) parts[i].SetPropertyBlock(saved[i][j], j);
        }
    }
}

public interface IDamageable
{
    void TakeDamage(float amount);
}
