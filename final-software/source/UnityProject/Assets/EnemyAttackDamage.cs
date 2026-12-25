using UnityEngine;

/// <summary>
/// 敌人攻击命中玩家时的公共结算入口。
/// 只认 PlayerHealth，所以不会误伤敌人自己、其他敌人或场景物体。
/// </summary>
public static class EnemyAttackDamage
{
    /// <summary>从任意碰撞体向上找玩家的 PlayerHealth；玩家已死亡时返回 null。</summary>
    public static PlayerHealth FindPlayer(Collider2D collider)
    {
        if (collider == null) return null;
        PlayerHealth player = collider.GetComponentInParent<PlayerHealth>();
        if (player == null || player.IsDead) return null;
        return player;
    }

    /// <summary>对碰撞体所属的玩家造成一次伤害；成功返回 true。</summary>
    public static bool TryDamage(Collider2D collider, float damage)
    {
        return TryDamage(collider, damage, collider != null ? collider.transform.position : Vector2.zero);
    }

    /// <summary>带伤害来源位置的版本，用于玩家受击击退方向。</summary>
    public static bool TryDamage(Collider2D collider, float damage, Vector2 sourceWorldPosition)
    {
        if (damage <= 0f) return false;
        PlayerHealth player = FindPlayer(collider);
        if (player == null) return false;
        player.TakeDamage(damage, sourceWorldPosition);
        return true;
    }

    /// <summary>
    /// 这个碰撞体是否属于“敌人角色”（BE / FE / 带 EnemyDummy 的敌人），
    /// 玩家不算（玩家身上有 PlayerHealth 时优先按玩家判断）。
    /// 敌人的远程子弹和冲锋可以用它来忽略其他敌人，避免攻击被 BE 挡住。
    /// </summary>
    public static bool IsEnemyCollider(Collider2D collider)
    {
        if (collider == null) return false;
        Transform t = collider.transform;

        // 如果这个碰撞体属于玩家，即使玩家用的是 BoxEnemy 外观，也不能当成“敌人”忽略
        if (t.GetComponentInParent<PlayerHealth>() != null) return false;

        if (t.GetComponentInParent<BoxEnemy>() != null) return true;
        if (t.GetComponentInParent<FloatingCrossEnemy>() != null) return true;
        if (t.GetComponentInParent<EnemyDummy>() != null) return true;
        return false;
    }
}
