using UnityEngine;
using System.Collections;
using System.Collections.Generic;

// 波次刷怪器：每波生成 N 个敌人，N 随波次递增；本波清空后进入下一波。
// maxWaves > 0 时到达波次上限会通知 GameManager 结束战斗并进入总结；maxWaves <= 0 时保持无限闯关。
// 敌人预制体需挂 EnemyDummy + Collider2D，并放在 Enemy 层（PlayerCombat 的 enemyLayer 命中判定依赖该层）。
public class EnemySpawner : MonoBehaviour
{
    public static EnemySpawner Instance { get; private set; }

    [Header("敌人预制体")]
    public GameObject enemyPrefab;
    [Tooltip("可选：多个敌人预制体。配置后优先于 enemyPrefab，用来在波次里混合地面/浮空敌人。")]
    public GameObject[] enemyPrefabs;
    [Tooltip("多个敌人预制体时轮流生成，避免连续刷出同一种敌人。")]
    public bool alternatePrefabs = true;

    [Header("刷怪点（配置则用之；留空则在半径内随机）")]
    public Transform[] spawnPoints;
    public float spawnRadius = 5f;

    [Header("波次设置")]
    [Tooltip("波次上限；<= 0 表示无限闯关")]
    public int maxWaves = 3;
    public int baseEnemiesPerWave = 3;       // 第1波敌人数量
    public int enemiesPerWaveIncrement = 2;  // 每波递增数量
    public float spawnInterval = 0.5f;       // 同波内逐个生成间隔
    public float timeBetweenWaves = 2f;      // 波次间歇

    private readonly List<GameObject> spawned = new List<GameObject>();
    private int aliveCount = 0;
    private bool spawning = false;
    private int nextPrefabIndex;
    private int nextSpawnPointIndex;

    /// <summary>当前仍存活的敌人数（供 HUD 使用）。</summary>
    public int AliveCount => aliveCount;
    public bool IsSpawning => spawning;

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
    }

    public void StartSpawning()
    {
        if (enemyPrefab == null && (enemyPrefabs == null || enemyPrefabs.Length == 0))
        {
            Debug.LogError("[EnemySpawner] 没有配置任何敌人预制体，无法刷怪");
            return;
        }
        nextPrefabIndex = 0;
        nextSpawnPointIndex = 0;
        spawning = true;
        StartCoroutine(SpawnWave(1));
    }

    public void StopSpawning()
    {
        spawning = false;
        StopAllCoroutines();
        ClearEnemies();
    }

    public void ClearEnemies()
    {
        foreach (var e in spawned) { if (e != null) Destroy(e); }
        spawned.Clear();
        aliveCount = 0;
    }

    IEnumerator SpawnWave(int wave)
    {
        if (!spawning) yield break;

        int count = baseEnemiesPerWave + (wave - 1) * enemiesPerWaveIncrement;
        if (GameManager.Instance != null) GameManager.Instance.SetWave(wave);
        Debug.Log($"[EnemySpawner] 第 {wave} 波，生成 {count} 个敌人");

        for (int i = 0; i < count; i++)
        {
            if (!spawning) yield break;
            SpawnOne();
            yield return new WaitForSeconds(spawnInterval);
        }

        // 等待本波清空
        while (aliveCount > 0 && spawning) yield return null;
        if (!spawning) yield break;

        if (maxWaves > 0 && wave >= maxWaves)
        {
            spawning = false;
            Debug.Log($"[EnemySpawner] 已达到波次上限 {maxWaves}，战斗结束");
            if (GameManager.Instance != null) GameManager.Instance.WaveLimitReached();
            yield break;
        }

        Debug.Log($"[EnemySpawner] 第 {wave} 波清空，{timeBetweenWaves}s 后进入下一波");
        yield return new WaitForSeconds(timeBetweenWaves);
        StartCoroutine(SpawnWave(wave + 1));
    }

    void SpawnOne()
    {
        Vector3 pos = GetSpawnPos();
        GameObject prefab = PickEnemyPrefab();
        if (prefab == null)
        {
            Debug.LogError("[EnemySpawner] 选不到有效的敌人预制体");
            return;
        }

        GameObject e = Instantiate(prefab, pos, Quaternion.identity);
        spawned.Add(e);
        aliveCount++;

        EnemyDummy dummy = e.GetComponent<EnemyDummy>();
        if (dummy != null)
        {
            dummy.OnDeath += OnEnemyDied;
            if (BattleStatsTracker.Instance != null)
                BattleStatsTracker.Instance.RecordEnemyType(dummy.enemyType);
        }
        else Debug.LogWarning("[EnemySpawner] 预制体上没有 EnemyDummy，击杀计数可能不准");
    }

    private GameObject PickEnemyPrefab()
    {
        if (enemyPrefabs != null && enemyPrefabs.Length > 0)
        {
            if (alternatePrefabs)
            {
                // 轮流挑选；跳过空槽位，避免一个空引用让整波刷不出来。
                for (int i = 0; i < enemyPrefabs.Length; i++)
                {
                    GameObject candidate = enemyPrefabs[nextPrefabIndex % enemyPrefabs.Length];
                    nextPrefabIndex = (nextPrefabIndex + 1) % enemyPrefabs.Length;
                    if (candidate != null) return candidate;
                }
            }
            else
            {
                int[] valid = new int[enemyPrefabs.Length];
                int validCount = 0;
                for (int i = 0; i < enemyPrefabs.Length; i++)
                {
                    if (enemyPrefabs[i] != null) valid[validCount++] = i;
                }
                if (validCount > 0)
                    return enemyPrefabs[valid[Random.Range(0, validCount)]];
            }
        }
        return enemyPrefab;
    }

    void OnEnemyDied()
    {
        aliveCount = Mathf.Max(0, aliveCount - 1);
    }

    Vector3 GetSpawnPos()
    {
        if (spawnPoints != null && spawnPoints.Length > 0)
        {
            // 轮流用刷怪点，避免一波多个敌人叠在同一个位置。
            for (int i = 0; i < spawnPoints.Length; i++)
            {
                Transform t = spawnPoints[(nextSpawnPointIndex + i) % spawnPoints.Length];
                if (t == null) continue;
                nextSpawnPointIndex = (nextSpawnPointIndex + i + 1) % spawnPoints.Length;
                return new Vector3(t.position.x, t.position.y, 0f); // z 归零，见下
            }
        }
        Vector2 circle = Random.insideUnitCircle * spawnRadius;
        Vector3 origin = transform.position;
        // 只取刷怪器的 x/y，z 固定为 0：
        // Physics2D 完全忽略 z，所以 z 不归零不影响碰撞；但 z 一旦被拉远到相机远裁剪面之外
        // （编辑器里 EnemySpawner 的 z 曾被拖到 1190，远超 camera 的 far=1000），
        // 敌人就会变成"看不见但能撞人、能扣血"的隐形碰撞体，表现为点击开始后凭空多出碰撞体积。
        return new Vector3(origin.x + circle.x, origin.y + circle.y, 0f);
    }
}
