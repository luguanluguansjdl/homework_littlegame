using UnityEngine;

/// <summary>
/// 攻击动作适配器基类。
/// 把现有的“只会播放动画”的攻击脚本统一成状态机可调用的原子动作：
///   · ActionId：策略表里的固定 id；
///   · IsRunning：攻击是否还在进行；
///   · Execute：按目标点启动一次攻击。
/// </summary>
public abstract class EnemyAttackAction : MonoBehaviour
{
    public abstract string ActionId { get; }
    public abstract bool IsRunning { get; }

    /// <summary>
    /// 开始一次攻击。targetWorldPoint 是攻击开始时锁定的玩家位置；
    /// target 是玩家 Transform，供需要持续追踪（例如跳起悬停）的攻击使用。
    /// </summary>
    public abstract void Execute(Vector2 targetWorldPoint, Transform target);

    /// <summary>生成默认选招规则；具体适配器会覆盖合理的初始距离/权重/冷却。</summary>
    public virtual EnemyAttackRule CreateDefaultRule()
    {
        return new EnemyAttackRule
        {
            id = ActionId,
            enabled = true,
            weight = 0.5f,
            minRange = 0f,
            maxRange = 5f,
            cooldown = 2f,
            recoverTime = 0.4f
        };
    }
}
