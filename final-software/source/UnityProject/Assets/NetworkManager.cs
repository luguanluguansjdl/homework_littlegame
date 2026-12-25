using UnityEngine;
using UnityEngine.Networking;
using System;
using System.Collections;
using System.Text;

public class NetworkManager : MonoBehaviour
{
    public static NetworkManager Instance;
    private string baseUrl = "http://localhost:5000/api";

    public int currentPlayerId = -1;
    public string currentUsername = "";

    void Awake() { Instance = this; DontDestroyOnLoad(gameObject); }

    // 通用 POST 请求
    public IEnumerator Post(string endpoint, string jsonBody, Action<string> callback)
    {
        string fullUrl = baseUrl + endpoint;
        Debug.Log($"开始请求: {fullUrl}"); // 打印完整的请求地址，看你拼的对不对

        var request = new UnityWebRequest(fullUrl, "POST");
        byte[] body = Encoding.UTF8.GetBytes(jsonBody);
        request.uploadHandler = new UploadHandlerRaw(body);
        request.downloadHandler = new DownloadHandlerBuffer();
        request.SetRequestHeader("Content-Type", "application/json");

        // 设置超时时间为 5 秒，防止 Unity 一直傻等
        request.timeout = 5;

        yield return request.SendWebRequest();

        // 打印详细结果
        if (request.result == UnityWebRequest.Result.Success)
        {
            Debug.Log($"请求成功: {request.downloadHandler.text}");
            callback?.Invoke(request.downloadHandler.text);
        }
        else
        {
            // 这里打印错误原因！
            Debug.LogError($"请求失败!!! 错误原因: {request.error}");
            Debug.LogError($"响应码: {request.responseCode}");
            Debug.LogError($"服务器返回的文本: {request.downloadHandler.text}");
        }
    }

    // 登录
    public void Login(string username, string password, Action<bool, string> onDone)
    {
        string json = $"{{\"username\":\"{username}\",\"password\":\"{password}\"}}";
        StartCoroutine(Post("/login", json, (response) => {
            // 用 JsonUtility 解析 response，判断 code 是否为 200
            // 成功则设置 currentPlayerId 和 currentUsername
            onDone?.Invoke(true, username);
        }));
    }

    // 保存存档
    public void SaveGame(string saveData)
    {
        string json = $"{{\"player_id\":{currentPlayerId},\"save_data\":\"{saveData}\"}}";
        StartCoroutine(Post("/save", json, (response) => {
            Debug.Log("存档成功");
        }));
    }

    // 上传分数
    public void SubmitScore(int score, string level)
    {
        string json = $"{{\"player_id\":{currentPlayerId},\"score\":{score},\"level\":\"{level}\"}}";
        StartCoroutine(Post("/score", json, null));
    }
}