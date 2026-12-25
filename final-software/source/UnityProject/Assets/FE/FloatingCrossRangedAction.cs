using UnityEngine;

/// <summary>浮空敌人「发射子弹」动作适配器（对应 FloatingCrossEnemyRangedAttack）。</summary>
[RequireComponent(typeof(FloatingCrossEnemyRangedAttack))]
public class FloatingCrossRangedAction : EnemyAttackAction
{
    [SerializeField] private FloatingCrossEnemyRangedAttack attack;

    public override string ActionId => "ranged";
    public override bool IsRunning => attack != null && attack.IsPlaying;

    private void Awake()
    {
        if (attack == null) attack = GetComponent<FloatingCrossEnemyRangedAttack>();
        if (attack == null) return;

        attack.testKey = KeyCode.None;
        attack.playOnStart = false;
    }

    public override void Execute(Vector2 targetWorldPoint, Transform target)
    {
        if (attack == null) return;
        attack.PlayRangedAttack(targetWorldPoint);
    }

    public override EnemyAttackRule CreateDefaultRule()
    {
        return new EnemyAttackRule
        {
            id = ActionId,
            enabled = true,
            weight = 0.45f,
            minRange = 2f,
            maxRange = 10f,
            cooldown = 1.8f,
            recoverTime = 0.3f
        };
    }
}
