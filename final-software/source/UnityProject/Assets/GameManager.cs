using UnityEngine;
using System;

// 游戏状态机 + 分数（击杀数）+ 波次的中枢。
// 职责：管理 Menu/Playing/GameOver 状态、计分、触发存档、广播事件给 UI。
public enum GameState { Menu, Playing, GameOver }

/// <summary>一场战斗结束的原因，用于总结界面区分胜利/失败。</summary>
public enum BattleEndReason { PlayerDied, WaveLimitReached }

public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    public GameState State { get; private set; } = GameState.Menu;
    public int Score { get; private set; }   // 击杀数 = 分数
    public int Wave { get; private set; }    // 当前波次

    // 供 UI 订阅的事件
    public event Action<int> OnScoreChanged;
    public event Action<int> OnWaveChanged;
    public event Action OnGameStarted;
    public event Action<int> OnGameOver;     // 参数：最终击杀数
    public event Action<BattleEndReason> OnBattleEnded; // 战斗结束（死亡或达到波次上限）

    /// <summary>最近一场战斗的结束原因；新开一局时清空。</summary>
    public BattleEndReason? EndReason { get; private set; }

    public bool IsBattleActive => State == GameState.Playing;

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
    }

    // 开始/重新开始一局：清零、重置玩家血量、清场并启动第一波
    public void StartGame()
    {
        Score = 0;
        Wave = 0;
        State = GameState.Playing;
        EndReason = null;

        PlayerHealth ph = FindObjectOfType<PlayerHealth>();
        if (ph != null) ph.ResetHealth();
        else Debug.LogWarning("[GameManager] 未找到 PlayerHealth，玩家血量未重置");

        if (EnemySpawner.Instance != null)
        {
            EnemySpawner.Instance.ClearEnemies();
            EnemySpawner.Instance.StartSpawning();
        }
        else Debug.LogWarning("[GameManager] 未找到 EnemySpawner，无法刷怪");

        Debug.Log("[GameManager] 游戏开始");
        OnScoreChanged?.Invoke(Score);
        OnWaveChanged?.Invoke(Wave);
        OnGameStarted?.Invoke();
    }

    // 敌人死亡时调用：击杀数 +1
    public void AddKill()
    {
        if (State != GameState.Playing) return;   // 非游戏态不计分
        Score++;
        Debug.Log($"[GameManager] 击杀 +1，当前击杀数 = {Score}");
        OnScoreChanged?.Invoke(Score);
    }

    public void SetWave(int wave)
    {
        Wave = wave;
        Debug.Log($"[GameManager] 进入第 {Wave} 波");
        OnWaveChanged?.Invoke(Wave);
    }

    // 玩家死亡时调用：结束游戏 + 存档（核心数据保存）
    public void GameOver()
    {
        if (State == GameState.GameOver) return;  // 防重复触发
        EndBattle(BattleEndReason.PlayerDied);
    }

    // 波次刷怪器清完最后一波时调用：战斗胜利并进入总结
    public void WaveLimitReached()
    {
        if (State != GameState.Playing) return;   // 只有战斗进行中才响应
        EndBattle(BattleEndReason.WaveLimitReached);
    }

    private void EndBattle(BattleEndReason reason)
    {
        if (State == GameState.GameOver) return;

        State = GameState.GameOver;
        EndReason = reason;
        Debug.Log($"[GameManager] 游戏结束（{reason}），最终击杀数 = {Score}");

        DataManager.SaveScore(Score);             // ← 2.2/2.4 的数据保存点

        if (EnemySpawner.Instance != null) EnemySpawner.Instance.StopSpawning();
        OnGameOver?.Invoke(Score);
        OnBattleEnded?.Invoke(reason);
    }

    public void BackToMenu()
    {
        State = GameState.Menu;
        if (EnemySpawner.Instance != null) EnemySpawner.Instance.StopSpawning();
        Debug.Log("[GameManager] 返回主菜单");
        OnScoreChanged?.Invoke(Score);
    }
}
