using UnityEngine;
using UnityEngine.Networking;
using System.Collections;

public class SimpleTest : MonoBehaviour
{
    void Start()
    {
        Debug.Log("===== 开始极简网络测试 =====");
        StartCoroutine(TestGet());
    }

    IEnumerator TestGet()
    {
        // 注意：这里换成了 GET 请求，用 localhost 代替 127.0.0.1
        string url = "http://localhost:5000/api/leaderboard";

        UnityWebRequest req = UnityWebRequest.Get(url);
        req.timeout = 5; // 强制 5 秒超时，把卡住的问题变成报错

        yield return req.SendWebRequest();

        if (req.result == UnityWebRequest.Result.Success)
        {
            Debug.Log("✅ 测试成功！后端返回: " + req.downloadHandler.text);
        }
        else
        {
            Debug.LogError("❌ 测试失败！错误: " + req.error);
            Debug.LogError("❌ 响应码: " + req.responseCode);
        }
    }
}