using UnityEngine;

/// <summary>浮空敌人「冲锋撞击」动作适配器（对应 FloatingCrossEnemyAttack）。</summary>
[RequireComponent(typeof(FloatingCrossEnemyAttack))]
public class FloatingCrossChargeAction : EnemyAttackAction
{
    [SerializeField] private FloatingCrossEnemyAttack attack;

    [Header("冲锋变种")]
    [Tooltip("策略规则 id。普通冲锋用 charge；同一敌人挂多个冲锋适配器时，用不同 id 区分预判变种")]
    [SerializeField] private string actionId = "charge";
    [Tooltip("Homing=直接追玩家；PredictJump=先瞄玩家上方再切回玩家；GroundSkim=先压低到地面附近再撞向玩家")]
    [SerializeField] private FloatingCrossEnemyAttack.ChargeAimMode aimMode = FloatingCrossEnemyAttack.ChargeAimMode.Homing;

    public override string ActionId => string.IsNullOrEmpty(actionId) ? "charge" : actionId.Trim();
    public override bool IsRunning => attack != null && attack.IsAttackPlaying;

    private void Awake()
    {
        if (attack == null) attack = GetComponent<FloatingCrossEnemyAttack>();
        if (attack == null) return;

        attack.testKey = KeyCode.None;
        attack.playOnStart = false;
    }

    public override void Execute(Vector2 targetWorldPoint, Transform target)
    {
        if (attack == null) return;
        attack.aimMode = aimMode;
        if (target != null)
            attack.PlayAttack(target);
        else
            attack.PlayAttack(targetWorldPoint);
    }

    public override EnemyAttackRule CreateDefaultRule()
    {
        return new EnemyAttackRule
        {
            id = ActionId,
            enabled = true,
            weight = aimMode == FloatingCrossEnemyAttack.ChargeAimMode.Homing ? 0.55f : 0.35f,
            minRange = 0f,
            maxRange = 7f,
            cooldown = 2.5f,
            recoverTime = 0.4f
        };
    }
}
