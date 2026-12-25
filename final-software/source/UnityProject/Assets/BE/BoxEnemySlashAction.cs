using UnityEngine;

/// <summary>地面敌人「劈砍」动作适配器（对应 BoxEnemyAttackFinisher）。</summary>
[RequireComponent(typeof(BoxEnemyAttackFinisher))]
public class BoxEnemySlashAction : EnemyAttackAction
{
    [SerializeField] private BoxEnemyAttackFinisher attack;

    public override string ActionId => "slash";
    public override bool IsRunning => attack != null && attack.IsPlaying;

    private void Awake()
    {
        if (attack == null) attack = GetComponent<BoxEnemyAttackFinisher>();
        if (attack == null) return;

        // 由 AI 接管后关闭调试输入；必须自动收招，否则打完一次后移动会被锁住
        attack.testKey = KeyCode.None;
        attack.previewScrub = false;
        attack.autoRecover = true;
    }

    public override void Execute(Vector2 targetWorldPoint, Transform target)
    {
        if (attack == null) return;
        attack.attackLeft = targetWorldPoint.x < attack.transform.position.x;
        attack.Play();
    }

    public override EnemyAttackRule CreateDefaultRule()
    {
        return new EnemyAttackRule
        {
            id = ActionId,
            enabled = true,
            weight = 0.55f,
            minRange = 0f,
            maxRange = 3.2f,
            cooldown = 2f,
            recoverTime = 0.35f
        };
    }
}
