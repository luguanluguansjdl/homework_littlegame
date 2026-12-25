using UnityEngine;
using System;
using System.IO;

// 核心数据持久化：本地 JSON 存档（不依赖 Flask，演示稳定）。
// 职责：读/写/清空存档；处理 文件不存在、空文件、格式错误、IO失败、非法值 等异常并记日志。
// 存档路径：Application.persistentDataPath/save.json
//   Windows 播放器构建： %USERPROFILE%\AppData\LocalLow\<公司名>\<产品名>\save.json
//   编辑器下运行同样写到 persistentDataPath。
public static class DataManager
{
    [Serializable]
    public class SaveData
    {
        public int highScore = 0;     // 历史最高击杀数
        public int lastScore = 0;     // 上一局击杀数
        public int playCount = 0;     // 游玩局数
        public string lastPlayed = ""; // 上次游玩时间
    }

    private static string SavePath
    {
        get { return Path.Combine(Application.persistentDataPath, "save.json"); }
    }

    // 读档：任何异常都降级为默认值，绝不崩溃
    public static SaveData Load()
    {
        try
        {
            if (!File.Exists(SavePath))
            {
                Debug.Log("[DataManager] 存档不存在（首次运行），使用默认值。路径=" + SavePath);
                return new SaveData();
            }

            string json = File.ReadAllText(SavePath);
            if (string.IsNullOrWhiteSpace(json))
            {
                Debug.LogWarning("[DataManager] 存档为空文件，使用默认值。");
                return new SaveData();
            }

            // 结构合法性预检：不是以 { 开头视为损坏（JsonUtility 对垃圾输入不一定抛异常）
            string trimmed = json.Trim();
            if (!trimmed.StartsWith("{"))
                throw new Exception("存档不是合法的 JSON 对象");

            SaveData data = JsonUtility.FromJson<SaveData>(json);
            if (data == null)
                throw new Exception("JsonUtility 解析返回 null");

            // 数据合法性校验（防越界/负值）
            if (data.highScore < 0) data.highScore = 0;
            if (data.lastScore < 0) data.lastScore = 0;
            if (data.playCount < 0) data.playCount = 0;

            Debug.Log($"[DataManager] 读档成功：highScore={data.highScore}, lastScore={data.lastScore}, playCount={data.playCount}");
            return data;
        }
        catch (Exception e)
        {
            Debug.LogError("[DataManager] 读档失败（格式错误或IO异常），使用默认值。错误：" + e.Message);
            BackupCorruptFile();
            return new SaveData();
        }
    }

    // 存档：更新最高分/上局分/局数；非法分数拒绝；IO异常不崩溃
    public static bool SaveScore(int score)
    {
        if (score < 0)
        {
            Debug.LogWarning($"[DataManager] 非法分数 {score}，拒绝保存。");
            return false;
        }
        try
        {
            SaveData data = Load();
            data.lastScore = score;
            data.playCount += 1;
            if (score > data.highScore) data.highScore = score;
            data.lastPlayed = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

            string json = JsonUtility.ToJson(data, true);
            File.WriteAllText(SavePath, json);
            Debug.Log($"[DataManager] 存档成功：lastScore={score}, highScore={data.highScore}, playCount={data.playCount}，路径={SavePath}");
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError("[DataManager] 存档失败（IO异常）：" + e.Message);
            return false;
        }
    }

    // 清空存档（用于"恢复样例数据/重置"演示）
    public static void ResetSave()
    {
        try
        {
            if (File.Exists(SavePath)) File.Delete(SavePath);
            Debug.Log("[DataManager] 存档已清空。");
        }
        catch (Exception e)
        {
            Debug.LogError("[DataManager] 清空存档失败：" + e.Message);
        }
    }

    // 损坏存档备份，便于事后定位（2.5 日志/异常证据）
    private static void BackupCorruptFile()
    {
        try
        {
            if (File.Exists(SavePath))
            {
                string bak = SavePath + ".corrupt.bak";
                File.Copy(SavePath, bak, true);
                Debug.LogWarning("[DataManager] 已备份损坏存档到 " + bak);
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[DataManager] 备份损坏存档失败：" + e.Message);
        }
    }
}
