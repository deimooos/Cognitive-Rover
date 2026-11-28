using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Captures the rover camera into a RenderTexture at a fixed interval, encodes it as JPG/Base64
/// and POSTs it, together with telemetry and collision reports, to the FastAPI bridge.
/// </summary>
public class RoverCameraStreamer : MonoBehaviour
{
    [Header("References")]
    public Camera roverCamera;
    public RoverController rover;

    [Header("Server")]
    public string serverUrl = "http://127.0.0.1:8000/analyze";
    [Tooltip("HTTP request timeout (seconds).")]
    public float requestTimeout = 30f;

    [Header("Capture")]
    [Tooltip("Seconds between two captures.")]
    public float captureInterval = 3f;
    public int width = 640;
    public int height = 480;
    [Range(10, 100)] public int jpgQuality = 75;
    [Tooltip("True: camera stays disabled and Render() is called only at capture time (cheaper).")]
    public bool manualRender = true;

    /// <summary>Raised with the raw response body of every successful request.</summary>
    public event Action<string> OnResponseReceived;

    private RenderTexture renderTexture;
    private Texture2D readbackTexture;
    private bool requestInFlight;

    private void Awake()
    {
        if (roverCamera == null) roverCamera = GetComponentInChildren<Camera>();
        if (rover == null) rover = GetComponent<RoverController>();

        if (roverCamera == null)
        {
            Debug.LogError("[Streamer] Rover camera reference is missing.", this);
            enabled = false;
            return;
        }

        renderTexture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
        renderTexture.Create();
        readbackTexture = new Texture2D(width, height, TextureFormat.RGB24, false);

        roverCamera.targetTexture = renderTexture;
        roverCamera.enabled = !manualRender;
    }

    private void Start()
    {
        StartCoroutine(CaptureLoop());
    }

    private IEnumerator CaptureLoop()
    {
        var wait = new WaitForSeconds(captureInterval);
        while (true)
        {
            yield return wait;

            if (requestInFlight)
            {
                Debug.Log("[Streamer] Previous request still in flight, frame skipped.");
                continue;
            }

            string base64 = CaptureBase64();
            StartCoroutine(PostFrame(base64));
        }
    }

    private string CaptureBase64()
    {
        if (manualRender) roverCamera.Render();

        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = renderTexture;
        readbackTexture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        readbackTexture.Apply(false);
        RenderTexture.active = previous;

        byte[] jpg = readbackTexture.EncodeToJPG(jpgQuality);
        return Convert.ToBase64String(jpg);
    }

    private IEnumerator PostFrame(string base64)
    {
        requestInFlight = true;

        Vector3 position = rover != null ? rover.transform.position : Vector3.zero;
        var payload = new AnalyzePayload
        {
            image_base64 = base64,
            mime_type = "image/jpeg",
            width = width,
            height = height,
            timestamp = Time.time,
            position = new[] { position.x, position.y, position.z },
            heading_deg = rover != null ? rover.HeadingDeg : 0f,
            speed = rover != null ? rover.CurrentSpeed : 0f,
            collisions = rover != null ? rover.ConsumeCollisionReports() : new CollisionReport[0]
        };

        byte[] body = Encoding.UTF8.GetBytes(JsonUtility.ToJson(payload));

        using (var request = new UnityWebRequest(serverUrl, UnityWebRequest.kHttpVerbPOST))
        {
            request.uploadHandler = new UploadHandlerRaw(body);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.timeout = Mathf.CeilToInt(requestTimeout);

            yield return request.SendWebRequest();

            if (request.result == UnityWebRequest.Result.Success)
            {
                string response = request.downloadHandler.text;
                Debug.Log($"[Streamer] Response: {response}");
                OnResponseReceived?.Invoke(response);
            }
            else
            {
                Debug.LogError($"[Streamer] Request failed: {request.error} | {request.downloadHandler?.text}");
            }
        }

        requestInFlight = false;
    }

    private void OnDestroy()
    {
        if (renderTexture != null) renderTexture.Release();
        if (readbackTexture != null) Destroy(readbackTexture);
    }
}

/// <summary>
/// Request body sent to POST /analyze. Field names are snake_case on purpose:
/// they are serialized with JsonUtility and must match the Pydantic models in main.py.
/// </summary>
[Serializable]
public class AnalyzePayload
{
    public string image_base64;
    public string mime_type;
    public int width;
    public int height;
    public float timestamp;
    public float[] position;
    public float heading_deg;
    public float speed;
    public CollisionReport[] collisions;
}