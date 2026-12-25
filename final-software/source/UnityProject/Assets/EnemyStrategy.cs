using System;
using UnityEngine;

/// <summary>
/// 单个攻击的选招规则。id 要与对应 EnemyAttackAction.ActionId 一致。
/// 这些数据都可以在 EnemyBrain 的 Inspector 里直接调整，后续也可以由外部 JSON 覆盖。
/// </summary>
[Serializable]
public class EnemyAttackRule
{
    [Tooltip("攻击 id：slash / jump_slam / charge / ranged")]
    public string id = "";

    [Tooltip("关闭后不会被选中")]
    public bool enabled = true;

    [Tooltip("基础权重，最终评分会基于它计算")]
    [Min(0f)] public float weight = 1f;

    [Tooltip("目标距离小于这个值时不选这招（世界单位）")]
    [Min(0f)] public float minRange = 0f;

    [Tooltip("目标距离大于这个值时不选这招（世界单位）")]
    [Min(0f)] public float maxRange = 5f;

    [Tooltip("攻击结束后，这招还要冷却多久才能再次被选择（秒）")]
    [Min(0f)] public float cooldown = 2f;

    [Tooltip("攻击结束后进入 Recover 状态多久（秒）")]
    [Min(0f)] public float recoverTime = 0.4f;

    // 运行时数据，不参与序列化
    [NonSerialized] public float nextReadyTime;
}

/// <summary>
/// 一个敌人的完整行为策略：全局决策节奏、移动保持距离、以及每个攻击的选招规则。
/// 状态机本身是固定的，策略只调整这些数值。
/// </summary>
[Serializable]
public class EnemyStrategy
{
    [Tooltip("两次决策之间的间隔（秒）")]
    [Min(0.01f)] public float decisionInterval = 0.35f;

    [Tooltip("没有选到攻击时希望和玩家保持的距离（世界单位）")]
    [Min(0f)] public float preferredRange = 2.8f;

    [Tooltip("距离在这个误差带内不移动，避免在目标距离附近反复抖动")]
    [Min(0f)] public float moveDeadzone = 0.4f;

    [Tooltip("生成后过多久开始行动（秒）")]
    [Min(0f)] public float spawnDelay = 0.2f;

    [Tooltip("连续使用同一招时，该招评分乘的系数：0 = 尽量不连续，1 = 不惩罚")]
    [Range(0f, 1f)] public float repeatWeightMultiplier = 0.4f;

    [Tooltip("仅浮空敌人使用：希望悬停在玩家上方多高（世界单位）")]
    public float airHeightOffset = 1.2f;

    [Tooltip("各攻击的选招规则；id 必须和攻击适配器提供的一致")]
    public EnemyAttackRule[] attacks = new EnemyAttackRule[0];

    public EnemyAttackRule FindRule(string id)
    {
        if (attacks == null || string.IsNullOrEmpty(id)) return null;

        for (int i = 0; i < attacks.Length; i++)
        {
            EnemyAttackRule rule = attacks[i];
            if (rule != null && rule.id == id) return rule;
        }
        return null;
    }
}
