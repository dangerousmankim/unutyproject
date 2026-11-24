using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Rendering;

/// <summary>
/// Gemini VLM(Vision-Language Model) 공용 클라이언트.
/// - 게임 내 임의 위치/방향에서 화면을 렌더링해 JPG로 캡처
/// - 이미지 + 텍스트 프롬프트를 Gemini generateContent API로 전송하고 텍스트 응답을 콜백으로 반환
/// - API 키가 없으면 IsOnline == false 이며, 각 기능은 로컬 시뮬레이션 응답으로 동작
///
/// API 키 설정 방법 (택1, 위에서부터 우선):
///   1) Inspector의 apiKey 필드
///   2) 환경 변수 GEMINI_API_KEY
///   3) 프로젝트 루트/UserSettings/GeminiApiKey.txt 파일 (.gitignore 처리됨)
/// </summary>
public class VlmClient : MonoBehaviour
{
    public static VlmClient Instance { get; private set; }

    [Header("--- [Gemini API 설정] ---")]
    [Tooltip("Gemini API 키 (비워두면 환경변수 GEMINI_API_KEY 또는 UserSettings/GeminiApiKey.txt 사용). 키를 씬에 저장해 커밋하지 않도록 주의")]
    [SerializeField] private string apiKey = "";

    [Tooltip("사용할 Gemini 모델 이름 (빠른 응답을 위해 flash 계열 권장)")]
    public string model = "gemini-2.5-flash";

    [Tooltip("동시에 처리할 최대 요청 수")]
    public int maxConcurrentRequests = 2;

    [Tooltip("요청 타임아웃(초)")]
    public int requestTimeoutSeconds = 20;

    [Header("--- [캡처 설정] ---")]
    public int captureWidth = 512;
    public int captureHeight = 288;
    [Range(30, 95)] public int jpgQuality = 70;

    public bool IsOnline => !string.IsNullOrEmpty(_resolvedKey);
    public int InFlight => _inFlight;
    public string LastError { get; private set; } = "";

    private string _resolvedKey;
    private int _inFlight;
    private Camera _captureCam;
    private RenderTexture _captureRT;
    private Texture2D _readbackTex;

    public static VlmClient GetOrCreate()
    {
        if (Instance != null) return Instance;
        VlmClient existing = FindFirstObjectByType<VlmClient>();
        if (existing != null) return existing;
        GameObject go = new GameObject("VLM_Client");
        return go.AddComponent<VlmClient>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
        ResolveApiKey();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (_captureRT != null) _captureRT.Release();
    }

    private void ResolveApiKey()
    {
        _resolvedKey = apiKey != null ? apiKey.Trim() : "";

        if (string.IsNullOrEmpty(_resolvedKey))
        {
            string env = Environment.GetEnvironmentVariable("GEMINI_API_KEY");
            if (!string.IsNullOrEmpty(env)) _resolvedKey = env.Trim();
        }

        if (string.IsNullOrEmpty(_resolvedKey))
        {
            try
            {
                string keyPath = Path.Combine(Application.dataPath, "..", "UserSettings", "GeminiApiKey.txt");
                if (File.Exists(keyPath)) _resolvedKey = File.ReadAllText(keyPath).Trim();
            }
            catch (Exception) { }
        }

        if (string.IsNullOrEmpty(_resolvedKey))
        {
            Debug.LogWarning("[VLM] Gemini API 키가 없어 오프라인 시뮬레이션 모드로 동작합니다. " +
                             "UserSettings/GeminiApiKey.txt 에 키를 넣거나 GEMINI_API_KEY 환경변수를 설정하세요.");
        }
        else
        {
            Debug.Log($"[VLM] Gemini 연결 준비 완료 (model: {model})");
        }
    }

    // ------------------------------------------------------------------
    // 캡처
    // ------------------------------------------------------------------

    /// <summary>
    /// 지정한 위치/방향/시야각에서 씬을 렌더링해 JPG 바이트로 반환합니다. (HUD/OnGUI는 포함되지 않음)
    /// </summary>
    public byte[] CaptureFromPose(Vector3 position, Quaternion rotation, float fov, Texture2D previewTarget = null)
    {
        EnsureCaptureResources();

        _captureCam.transform.SetPositionAndRotation(position, rotation);
        _captureCam.fieldOfView = fov;

        RenderToTexture(_captureCam, _captureRT);

        RenderTexture prev = RenderTexture.active;
        RenderTexture.active = _captureRT;
        _readbackTex.ReadPixels(new Rect(0, 0, captureWidth, captureHeight), 0, 0);
        _readbackTex.Apply(false);
        RenderTexture.active = prev;

        if (previewTarget != null)
        {
            if (previewTarget.width == captureWidth && previewTarget.height == captureHeight)
            {
                previewTarget.SetPixels32(_readbackTex.GetPixels32());
                previewTarget.Apply(false);
            }
        }

        return _readbackTex.EncodeToJPG(jpgQuality);
    }

    public byte[] CaptureFromCamera(Camera source, Texture2D previewTarget = null)
    {
        if (source == null) return null;
        return CaptureFromPose(source.transform.position, source.transform.rotation, source.fieldOfView, previewTarget);
    }

    public Texture2D CreatePreviewTexture()
    {
        return new Texture2D(captureWidth, captureHeight, TextureFormat.RGB24, false);
    }

    private void EnsureCaptureResources()
    {
        if (_captureCam == null)
        {
            GameObject camObj = new GameObject("VLM_CaptureCamera");
            camObj.transform.SetParent(transform, false);
            _captureCam = camObj.AddComponent<Camera>();
            _captureCam.enabled = false; // 수동 렌더링 전용
            _captureCam.nearClipPlane = 0.05f;
            _captureCam.farClipPlane = 120f;
            _captureCam.clearFlags = CameraClearFlags.Skybox;
        }

        if (_captureRT == null || _captureRT.width != captureWidth || _captureRT.height != captureHeight)
        {
            if (_captureRT != null) _captureRT.Release();
            _captureRT = new RenderTexture(captureWidth, captureHeight, 24, RenderTextureFormat.ARGB32);
            _captureRT.Create();
            _readbackTex = new Texture2D(captureWidth, captureHeight, TextureFormat.RGB24, false);
        }
    }

    private static void RenderToTexture(Camera cam, RenderTexture rt)
    {
        // URP(Unity 6)에서는 RenderRequest API를 우선 사용, 미지원 시 Camera.Render()로 대체
        RenderPipeline.StandardRequest request = new RenderPipeline.StandardRequest();
        if (RenderPipeline.SupportsRenderRequest(cam, request))
        {
            request.destination = rt;
            RenderPipeline.SubmitRenderRequest(cam, request);
        }
        else
        {
            RenderTexture prevTarget = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = prevTarget;
        }
    }

    // ------------------------------------------------------------------
    // Gemini 요청
    // ------------------------------------------------------------------

    /// <summary>
    /// 이미지(0장 이상) + 프롬프트를 Gemini에 보내고, 응답 텍스트(실패 시 null)를 콜백으로 전달합니다.
    /// </summary>
    public bool Ask(string prompt, List<byte[]> jpgImages, Action<string> onResult, bool jsonResponse = false, int maxOutputTokens = 300)
    {
        if (!IsOnline)
        {
            onResult?.Invoke(null);
            return false;
        }
        if (_inFlight >= maxConcurrentRequests) return false;

        StartCoroutine(AskRoutine(prompt, jpgImages, onResult, jsonResponse, maxOutputTokens));
        return true;
    }

    public bool Ask(string prompt, byte[] jpgImage, Action<string> onResult, bool jsonResponse = false, int maxOutputTokens = 300)
    {
        List<byte[]> list = new List<byte[]>();
        if (jpgImage != null) list.Add(jpgImage);
        return Ask(prompt, list, onResult, jsonResponse, maxOutputTokens);
    }

    private IEnumerator AskRoutine(string prompt, List<byte[]> images, Action<string> onResult, bool jsonResponse, int maxOutputTokens)
    {
        _inFlight++;
        string body = BuildRequestJson(prompt, images, jsonResponse, maxOutputTokens);
        string url = $"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent";

        using (UnityWebRequest req = new UnityWebRequest(url, "POST"))
        {
            req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            req.SetRequestHeader("x-goog-api-key", _resolvedKey);
            req.timeout = requestTimeoutSeconds;

            yield return req.SendWebRequest();

            _inFlight = Mathf.Max(0, _inFlight - 1);

            if (req.result != UnityWebRequest.Result.Success)
            {
                LastError = $"{req.responseCode} {req.error}";
                Debug.LogWarning($"[VLM] 요청 실패: {LastError}\n{req.downloadHandler.text}");
                onResult?.Invoke(null);
                yield break;
            }

            string text = ExtractText(req.downloadHandler.text);
            if (string.IsNullOrEmpty(text))
            {
                LastError = "빈 응답";
                Debug.LogWarning($"[VLM] 응답 파싱 실패: {req.downloadHandler.text}");
            }
            else
            {
                LastError = "";
            }
            onResult?.Invoke(string.IsNullOrEmpty(text) ? null : text.Trim());
        }
    }

    private string BuildRequestJson(string prompt, List<byte[]> images, bool jsonResponse, int maxOutputTokens)
    {
        StringBuilder sb = new StringBuilder(1024);
        sb.Append("{\"contents\":[{\"role\":\"user\",\"parts\":[");
        sb.Append("{\"text\":\"").Append(EscapeJson(prompt)).Append("\"}");
        if (images != null)
        {
            for (int i = 0; i < images.Count; i++)
            {
                if (images[i] == null || images[i].Length == 0) continue;
                sb.Append(",{\"inline_data\":{\"mime_type\":\"image/jpeg\",\"data\":\"");
                sb.Append(Convert.ToBase64String(images[i]));
                sb.Append("\"}}");
            }
        }
        sb.Append("]}],\"generationConfig\":{");
        sb.Append("\"temperature\":0.4,");
        sb.Append("\"maxOutputTokens\":").Append(maxOutputTokens);
        if (jsonResponse) sb.Append(",\"responseMimeType\":\"application/json\"");
        // 2.5 계열은 기본 '생각(thinking)'이 켜져 지연이 커지므로 게임용으로 꺼둠
        if (model.Contains("2.5")) sb.Append(",\"thinkingConfig\":{\"thinkingBudget\":0}");
        sb.Append("}}");
        return sb.ToString();
    }

    private static string EscapeJson(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        StringBuilder sb = new StringBuilder(s.Length + 16);
        foreach (char c in s)
        {
            switch (c)
            {
                case '\\': sb.Append("\\\\"); break;
                case '"': sb.Append("\\\""); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                    else sb.Append(c);
                    break;
            }
        }
        return sb.ToString();
    }

    [Serializable] private class GeminiPart { public string text; }
    [Serializable] private class GeminiContent { public GeminiPart[] parts; }
    [Serializable] private class GeminiCandidate { public GeminiContent content; }
    [Serializable] private class GeminiResponse { public GeminiCandidate[] candidates; }

    private static string ExtractText(string json)
    {
        try
        {
            GeminiResponse resp = JsonUtility.FromJson<GeminiResponse>(json);
            if (resp == null || resp.candidates == null || resp.candidates.Length == 0) return null;
            GeminiContent content = resp.candidates[0].content;
            if (content == null || content.parts == null) return null;

            StringBuilder sb = new StringBuilder();
            foreach (GeminiPart p in content.parts)
            {
                if (p != null && !string.IsNullOrEmpty(p.text)) sb.Append(p.text);
            }
            return sb.ToString();
        }
        catch (Exception)
        {
            return null;
        }
    }
}

