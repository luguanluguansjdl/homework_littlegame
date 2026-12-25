using UnityEngine;

/// <summary>
/// 地面敌人的公共地面查询。
///
/// 除了跳过自己的碰撞体，还会跳过所有“角色”的碰撞体：
/// 玩家、其他地面敌人、浮空敌人、带血量的敌人。
/// 这样即使大家暂时都在 Default 层（groundMask 也是 Default），
/// 也不会把另一个敌人或玩家的头顶当成地面，把地面敌人顶到对方头上。
///
/// 最稳妥的做法仍然是：地面放 Ground 层，groundMask 只勾 Ground 层。
/// 这里的过滤是防止层配置不严谨时的兜底。
/// </summary>
public static class BoxEnemyGround
{
    private static readonly RaycastHit2D[] Hits = new RaycastHit2D[32];

    /// <summary>从 origin 向下找最高的非角色地面点；找不到时返回 fallbackY。</summary>
    public static float ResolveGroundY(Transform self, Vector2 origin, LayerMask groundMask, float fallbackY)
    {
        if (groundMask.value == 0) return fallbackY;

        int count = Physics2D.RaycastNonAlloc(origin, Vector2.down, Hits, 100f, groundMask);
        float best = float.NegativeInfinity;

        for (int i = 0; i < count; i++)
        {
            RaycastHit2D hit = Hits[i];
            Collider2D col = hit.collider;
            if (col == null) continue;

            // 自己身上的碰撞体不算地面
            if (col.transform == self || col.transform.IsChildOf(self)) continue;

            // 玩家和其他敌人也不算地面
            if (IsCharacterCollider(col)) continue;

            if (hit.point.y > best) best = hit.point.y;
        }

        return float.IsNegativeInfinity(best) ? fallbackY : best;
    }

    /// <summary>这个碰撞体是否属于某个角色（玩家 / 敌人），而不是地面。</summary>
    public static bool IsCharacterCollider(Collider2D col)
    {
        if (col == null) return false;
        Transform t = col.transform;

        if (t.GetComponentInParent<BoxEnemy>() != null) return true;
        if (t.GetComponentInParent<FloatingCrossEnemy>() != null) return true;
        if (t.GetComponentInParent<PlayerHealth>() != null) return true;
        if (t.GetComponentInParent<EnemyDummy>() != null) return true;
        if (t.GetComponentInParent<PlayerController>() != null) return true;
        if (t.GetComponentInParent<PlayerCombat>() != null) return true;
        return false;
    }
}
