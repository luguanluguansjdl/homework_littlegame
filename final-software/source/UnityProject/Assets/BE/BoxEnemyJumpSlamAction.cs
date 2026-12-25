using UnityEngine;

/// <summary>地面敌人「跳起下砸」动作适配器（对应 BoxEnemyJumpSpin）。</summary>
[RequireComponent(typeof(BoxEnemyJumpSpin))]
public class BoxEnemyJumpSlamAction : EnemyAttackAction
{
    [SerializeField] private BoxEnemyJumpSpin attack;

    public override string ActionId => "jump_slam";
    public override bool IsRunning => attack != null && attack.IsPlaying;

    private void Awake()
    {
        if (attack == null) attack = GetComponent<BoxEnemyJumpSpin>();
        if (attack == null) return;

        attack.testKey = KeyCode.None;
        attack.previewScrub = false;
    }

    public override void Execute(Vector2 targetWorldPoint, Transform target)
    {
        if (attack == null) return;
        attack.attackLeft = targetWorldPoint.x < attack.transform.position.x;
        attack.target = target;
        attack.Play();
    }

    public override EnemyAttackRule CreateDefaultRule()
    {
        return new EnemyAttackRule
        {
            id = ActionId,
            enabled = true,
            weight = 0.45f,
            minRange = 0f,
            maxRange = 1.8f,
            cooldown = 3f,
            recoverTime = 0.35f
        };
    }
}
