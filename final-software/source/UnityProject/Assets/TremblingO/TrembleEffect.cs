using UnityEngine;

/// <summary>
/// 通用“颤动”组件：在自己的基准局部姿态上叠加快速、独立的噪声偏移。
/// 不依赖任何敌人脚本，以后任何需要“快速抖动”的动画都可以直接复用它。
///
/// 用法：
///   · 挂到一个“视觉子物体”上，让父节点继续负责正常的位移/旋转/缩放/公转；
///   · 本脚本只修改自己的 localPosition / localRotation，两者都是加法式的，不会覆盖父级动画；
///   · 开始时把当前局部姿态记为基准，停止（OnDisable / StopShaking）时精确恢复；
///   · 每个实例用不同的噪声种子，所以多个物体同时颤动时互不同步；
///   · 通过 SetIntensity(0..1) 可以淡入/淡出，通过 StartShaking / StopShaking 开关。
///
/// 注意：如果你希望它跟着另一个脚本的局部动画一起动，请把它挂到该物体的子物体上，
/// 或者让另一个脚本只驱动它的父级；不要同时有第二个脚本每帧改写本物体的 localPosition/rotation。
/// </summary>
[DefaultExecutionOrder(1000)]
public class TrembleEffect : MonoBehaviour
{
    [Header("开关")]
    [Tooltip("组件启用时自动开始颤动；由外部脚本控制时可以关掉")]
    public bool playOnEnable = true;

    [Header("颤动参数")]
    [Tooltip("颤动速度（每秒噪声推进量）；越大越急促")]
    [Min(0f)] public float frequency = 26f;
    [Tooltip("X / Y 两个方向的最大位置偏移（本物体的局部单位，实际范围为 ±该值）")]
    public Vector2 positionAmplitude = new Vector2(0.010f, 0.010f);
    [Tooltip("最大旋转偏移（度，实际范围为 ±该值）")]
    [Min(0f)] public float rotationAmplitude = 4.5f;
    [Tooltip("当前颤动强度：0 = 停在基准姿态，1 = 全幅颤动")]
    [Range(0f, 1f)] public float intensity = 1f;
    [Tooltip("噪声种子：0 = 自动（每个实例不同）；非 0 = 固定种子，方便复现")]
    public int seed = 0;
    [Tooltip("使用 unscaledTime（Time.timeScale = 0 时也能颤动）")]
    public bool useUnscaledTime = false;

    private Vector3 baseLocalPosition;
    private Quaternion baseLocalRotation = Quaternion.identity;
    private bool baseCaptured;
    private bool initialized;
    private int autoSeed;

    /// <summary>当前是否处于颤动状态（可能强度为 0）。</summary>
    public bool IsShaking { get; private set; }

    public Vector3 BaseLocalPosition => baseLocalPosition;
    public Quaternion BaseLocalRotation => baseLocalRotation;

    private int EffectiveSeed => seed != 0 ? seed : autoSeed;

    void Awake()
    {
        EnsureInitialized();
    }

    void OnEnable()
    {
        EnsureInitialized();
        if (playOnEnable && !IsShaking) StartShaking();
    }

    void OnDisable()
    {
        StopShaking();
    }

    private void EnsureInitialized()
    {
        if (initialized) return;
        initialized = true;
        autoSeed = Mathf.Abs(GetInstanceID()) % 100000 + 1;
    }

    /// <summary>
    /// 开始颤动：把当前局部姿态记为基准姿态。
    /// 如果已经处于颤动状态，不会重复记录（避免把上一帧的抖动当成新的基准）。
    /// </summary>
    public void StartShaking()
    {
        EnsureInitialized();
        if (IsShaking) return;

        baseLocalPosition = transform.localPosition;
        baseLocalRotation = transform.localRotation;
        baseCaptured = true;
        IsShaking = true;
    }

    /// <summary>停止颤动，并恢复开始时的基准局部姿态。</summary>
    public void StopShaking()
    {
        if (!IsShaking) return;

        IsShaking = false;
        if (!baseCaptured) return;

        transform.localPosition = baseLocalPosition;
        transform.localRotation = baseLocalRotation;
    }

    public void SetShaking(bool on)
    {
        if (on) StartShaking();
        else StopShaking();
    }

    /// <summary>设置颤动强度（0..1）。可以每帧调用来做淡入/淡出。</summary>
    public void SetIntensity(float value)
    {
        intensity = Mathf.Clamp01(value);
    }

    /// <summary>运行时换一个随机种子，并切回自动种子模式。</summary>
    public void RandomizeSeed()
    {
        autoSeed = Random.Range(1, 100000);
        seed = 0;
    }

    void LateUpdate()
    {
        if (!IsShaking || !baseCaptured) return;

        float w = Mathf.Clamp01(intensity);
        if (w <= 0.0001f)
        {
            transform.localPosition = baseLocalPosition;
            transform.localRotation = baseLocalRotation;
            return;
        }

        float t = (useUnscaledTime ? Time.unscaledTime : Time.time) * Mathf.Max(0f, frequency);
        float s = EffectiveSeed * 0.713f;

        // 每个轴、每个实例的噪声样本都不同，所以四片不会同相抖动。
        float nx = Noise(t, s, 13.1f, 27.7f);
        float ny = Noise(t, s, 61.3f, 89.9f);
        float nr = Noise(t, s, 127.1f, 173.3f);

        Vector2 offset = new Vector2(
            nx * 2f * Mathf.Max(0f, positionAmplitude.x),
            ny * 2f * Mathf.Max(0f, positionAmplitude.y)) * w;
        float angle = nr * 2f * Mathf.Max(0f, rotationAmplitude) * w;

        transform.localPosition = baseLocalPosition + (Vector3)offset;
        transform.localRotation = baseLocalRotation * Quaternion.Euler(0f, 0f, angle);
    }

    // 两层 Perlin 噪声：基础起伏 + 更乱的细节；返回值约在 [-0.5, 0.5] 内。
    private static float Noise(float t, float seed, float offX, float offY)
    {
        float a = Mathf.PerlinNoise(t + seed + offX, seed * 1.37f + offY) - 0.5f;
        float b = Mathf.PerlinNoise(t * 2.17f + seed + offX + 41.7f, seed * 0.61f + offY + 19.3f) - 0.5f;
        return a * 0.65f + b * 0.35f;
    }
}
