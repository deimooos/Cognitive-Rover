using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

// Grabs a frame from the rover camera every few seconds and posts it, with telemetry
// and pending collisions, to the FastAPI bridge.
public class RoverCameraStreamer : MonoBehaviour
{
    [Header("References")]
    public Camera roverCamera;
    public RoverController rover;

    [Header("Server")]
    public string serverUrl = "http://127.0.0.1:8000/analyze";
    public float requestTimeout = 30f;

    [Header("Capture")]
    public float captureInterval = 3f;
    public int width = 640;
    public int height = 480;
    [Range(10, 100)] public int jpgQuality = 75;
    public bool manualRender = true;     // camera stays off; Render() is called only when capturing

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

            // Skip this frame if the server has not answered the previous one yet.
            if (requestInFlight)
            {
                Debug.Log("[Streamer] Previous request still in flight, frame skipped.");
                continue;
            }

            StartCoroutine(PostFrame(CaptureBase64()));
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

        return Convert.ToBase64String(readbackTexture.EncodeToJPG(jpgQuality));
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
                Debug.Log($"[Streamer] Response: {request.downloadHandler.text}");
                OnResponseReceived?.Invoke(request.downloadHandler.text);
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

// Request body for POST /analyze. Field names must match the Pydantic model in main.py.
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