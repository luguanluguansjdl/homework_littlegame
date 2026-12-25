using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 通用敌人受击闪白。
///
/// 用法：
///   · 挂在敌人根节点上即可；也可以不挂，任何伤害来源调用 EnemyHitFlash.GetOrCreate(目标) 或 FlashFor(目标)，
///     会沿碰撞体向上找到 EnemyDummy / BoxEnemy / FloatingCrossEnemy 的根节点并自动补组件；
///   · 自动收集敌人根节点下的 SpriteRenderer，受击时临时换成纯白剪影材质，结束后恢复；
///   · 默认只处理 Sprite 类着色器。FE 核心能量球是自定义 Shader，形状不是 sprite 的 alpha，
///     直接替换会闪成一个白方块，所以默认跳过；需要的话把 onlySpriteShaders 关掉。
///
/// 触发点：
///   · EnemyDummy.TakeDamage 会自动调用一次；
///   · PlayerNailAttack 命中 BE/FE/EnemyDummy 时也会调用（BE/FE 目前没有 EnemyDummy 时也能闪）。
/// </summary>
[DisallowMultipleComponent]
public class EnemyHitFlash : MonoBehaviour
{
    [Header("闪白")]
    [Tooltip("一次受击闪白持续多久（秒）")]
    [Min(0.01f)] public float flashDuration = 0.08f;
    [Tooltip("闪白颜色；默认纯白")]
    public Color flashColor = Color.white;
    [Tooltip("按不受 Time.timeScale 影响的时间计时")]
    public bool useUnscaledTime = false;
    [Tooltip("连子物体一起收集 SpriteRenderer")]
    public bool includeChildren = true;
    [Tooltip("只替换使用 Sprite 类着色器的 SpriteRenderer；关掉后自定义 Shader 的 sprite 也会被替换成白色剪影")]
    public bool onlySpriteShaders = true;

    private class Entry
    {
        public SpriteRenderer renderer;
        public Material originalMaterial;
        public Material flashMaterial;
        public Color originalColor;
        public bool flashable;
    }

    private readonly List<Entry> entries = new List<Entry>();
    private bool flashing;
    private float timer;

    private static Shader flashShader;
    private static bool warnedMissingShader;
    private const string FlashShaderName = "Hidden/EnemyHitFlash";

    private void Awake()
    {
        Collect();
    }

    private void OnDisable()
    {
        Restore();
    }

    private void OnDestroy()
    {
        Restore();
        for (int i = 0; i < entries.Count; i++)
        {
            Material m = entries[i].flashMaterial;
            if (m != null)
            {
                if (Application.isPlaying) Destroy(m);
                else DestroyImmediate(m);
            }
        }
        entries.Clear();
    }

    private void Update()
    {
        if (!flashing) return;

        timer -= useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
        if (timer <= 0f) Restore();
    }

    /// <summary>按默认时长闪一次。</summary>
    public void Flash()
    {
        Flash(flashDuration);
    }

    /// <summary>闪白 duration 秒；如果已经在闪，就重置计时，不会把当前闪白材质当成原始材质保存。</summary>
    public void Flash(float duration)
    {
        if (duration <= 0f) return;

        if (!flashing)
            Collect();

        ApplyFlash();
        timer = duration;
        flashing = true;
    }

    /// <summary>找到敌人根节点上的 EnemyHitFlash；没有就自动补一个。返回为 null 表示 target 无效。</summary>
    public static EnemyHitFlash GetOrCreate(Component target)
    {
        if (target == null) return null;

        EnemyHitFlash flash = target.GetComponentInParent<EnemyHitFlash>();
        if (flash != null) return flash;

        Transform root = FindEnemyRoot(target.transform);
        if (root == null) root = target.transform;

        flash = root.GetComponent<EnemyHitFlash>();
        if (flash == null) flash = root.gameObject.AddComponent<EnemyHitFlash>();
        return flash;
    }

    /// <summary>找到或创建，然后立刻闪一次。</summary>
    public static EnemyHitFlash FlashFor(Component target)
    {
        EnemyHitFlash flash = GetOrCreate(target);
        if (flash != null) flash.Flash();
        return flash;
    }

    private static Transform FindEnemyRoot(Transform t)
    {
        if (t == null) return null;

        EnemyDummy dummy = t.GetComponentInParent<EnemyDummy>();
        if (dummy != null) return dummy.transform;

        BoxEnemy box = t.GetComponentInParent<BoxEnemy>();
        if (box != null) return box.transform;

        FloatingCrossEnemy floating = t.GetComponentInParent<FloatingCrossEnemy>();
        if (floating != null) return floating.transform;

        return null;
    }

    private void Collect()
    {
        // 正在闪白时不要重新收集，否则会把 flashMaterial 当成原始材质保存。
        if (flashing) return;

        SpriteRenderer[] found = includeChildren
            ? GetComponentsInChildren<SpriteRenderer>(true)
            : GetComponents<SpriteRenderer>();
        HashSet<SpriteRenderer> alive = new HashSet<SpriteRenderer>(found);

        // 清掉已经被销毁的 renderer 条目
        for (int i = entries.Count - 1; i >= 0; i--)
        {
            Entry entry = entries[i];
            if (entry.renderer == null || !alive.Contains(entry.renderer))
            {
                if (entry.flashMaterial != null)
                {
                    if (Application.isPlaying) Destroy(entry.flashMaterial);
                    else DestroyImmediate(entry.flashMaterial);
                }
                entries.RemoveAt(i);
            }
        }

        for (int i = 0; i < found.Length; i++)
        {
            SpriteRenderer sr = found[i];
            if (sr == null) continue;

            Entry entry = FindEntry(sr);
            if (entry == null)
            {
                entry = new Entry { renderer = sr };
                entries.Add(entry);
            }

            // 只有不在闪白时才会走到这里，此时 sr.sharedMaterial 一定是原始材质。
            entry.originalMaterial = sr.sharedMaterial;
            entry.originalColor = sr.color;
            entry.flashable = IsFlashable(sr, entry.originalMaterial);
        }
    }

    private Entry FindEntry(SpriteRenderer sr)
    {
        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].renderer == sr) return entries[i];
        }
        return null;
    }

    private bool IsFlashable(SpriteRenderer sr, Material original)
    {
        if (sr == null || sr.sprite == null || sr.sprite.texture == null) return false;
        if (original == null) return false;

        if (onlySpriteShaders)
        {
            Shader shader = original.shader;
            if (shader == null) return false;
            if (shader.name.IndexOf("Sprite", StringComparison.OrdinalIgnoreCase) < 0) return false;
        }

        return true;
    }

    private void ApplyFlash()
    {
        Shader shader = GetFlashShader();

        for (int i = 0; i < entries.Count; i++)
        {
            Entry entry = entries[i];
            if (entry.renderer == null || !entry.flashable) continue;

            if (shader == null)
            {
                // 极端兜底：找不到闪白 Shader 时只染白 SpriteRenderer.color（不会真正变成白色剪影）
                entry.renderer.color = flashColor;
                continue;
            }

            if (entry.flashMaterial == null)
            {
                entry.flashMaterial = new Material(shader)
                {
                    name = "EnemyHitFlash (Runtime)",
                    hideFlags = HideFlags.HideAndDontSave
                };
            }

            Sprite sprite = entry.renderer.sprite;
            Texture texture = sprite != null ? sprite.texture : null;
            if (texture == null && entry.originalMaterial != null) texture = entry.originalMaterial.mainTexture;
            if (texture != null) entry.flashMaterial.SetTexture("_MainTex", texture);
            entry.flashMaterial.SetColor("_FlashColor", flashColor);

            entry.renderer.sharedMaterial = entry.flashMaterial;
            entry.renderer.color = Color.white;
        }
    }

    private void Restore()
    {
        if (!flashing) return;

        for (int i = 0; i < entries.Count; i++)
        {
            Entry entry = entries[i];
            if (entry.renderer == null) continue;

            entry.renderer.sharedMaterial = entry.originalMaterial;
            entry.renderer.color = entry.originalColor;
        }

        flashing = false;
        timer = 0f;
    }

    private static Shader GetFlashShader()
    {
        if (flashShader != null) return flashShader;
        flashShader = Resources.Load<Shader>("EnemyHitFlash");
        if (flashShader == null) flashShader = Shader.Find(FlashShaderName);
        if (flashShader == null && !warnedMissingShader)
        {
            warnedMissingShader = true;
            Debug.LogWarning("[EnemyHitFlash] 找不到 Shader \"" + FlashShaderName + "\"，敌人受击闪白会退化为颜色染色。请检查 Assets/Resources/EnemyHitFlash.shader。");
        }
        return flashShader;
    }
}
