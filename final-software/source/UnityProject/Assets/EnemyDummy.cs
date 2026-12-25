using UnityEngine;
using System;

// ⚠️ 用本文件替换原 Assets/enemies.cs（删除 enemies.cs，避免 EnemyDummy 类重复定义）。
// 在原"受击扣血→死亡销毁"基础上新增：
//   1) 死亡回报击杀数（GameManager.AddKill）+ 死亡事件（供 EnemySpawner 计数）
//   2) 对玩家的接触伤害（让玩家会死，闭环成立）
//   3) 负伤害校验
public class EnemyDummy : MonoBehaviour, IDamageable
{
    public float hp = 30f;

    [Header("统计 / 识别")]
    [Tooltip("写进战斗总结 enemy_type 的敌人类型名，例如 box_enemy / floating_cross")]
    public string enemyType = "box_enemy";

    [Header("对玩家的接触伤害")]
    public float contactDamage = 10f;
    public float contactDamageCooldown = 1f; // 同一敌人两次接触伤害的最小间隔，避免瞬秒
    private float lastContactTime = -999f;

    public event Action OnDeath;

    public void TakeDamage(float damage)
    {
        if (damage < 0) { Debug.LogWarning("[EnemyDummy] 负伤害被忽略"); return; }
        hp -= damage;
        Debug.Log($"[EnemyDummy] 受到 {damage} 伤害，剩余 HP {hp}");
        if (damage > 0f) EnemyHitFlash.FlashFor(this);
        if (hp <= 0) Die();
    }

    void Die()
    {
        Debug.Log("[EnemyDummy] 死亡");
        OnDeath?.Invoke();                                   // 通知刷怪器：存活数 -1
        if (GameManager.Instance != null) GameManager.Instance.AddKill(); // 通知计分
        Destroy(gameObject);
    }

    // 接触伤害：兼容"碰撞"与"触发"两种碰撞体设置
    void OnCollisionEnter2D(Collision2D col) { TryDamagePlayer(col.gameObject); }
    void OnCollisionStay2D(Collision2D col) { TryDamagePlayer(col.gameObject); }
    void OnTriggerEnter2D(Collider2D other) { TryDamagePlayer(other.gameObject); }

    void TryDamagePlayer(GameObject obj)
    {
        if (obj == null) return;
        if (Time.time - lastContactTime < contactDamageCooldown) return;

        PlayerHealth ph = obj.GetComponent<PlayerHealth>();
        if (ph != null)
        {
            lastContactTime = Time.time;
            ph.TakeDamage(contactDamage, transform.position);
        }
    }
}
