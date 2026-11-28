using System;
using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Controlled-physics rover movement driven by Rigidbody.MovePosition / MoveRotation.
/// Detects obstacle collisions via OnCollisionEnter and buffers them as reports.
/// Supports manual (keyboard) and external (VLM decision layer) control modes.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class RoverController : MonoBehaviour
{
    [Header("Movement")]
    [Tooltip("Maximum forward/backward speed (m/s).")]
    public float maxSpeed = 4f;
    [Tooltip("Acceleration and deceleration rate (m/s^2).")]
    public float acceleration = 6f;
    [Tooltip("Turn rate (degrees/second).")]
    public float turnSpeed = 90f;

    [Header("Control Mode")]
    [Tooltip("True: keyboard control. False: commands come from SetCommand() (VLM).")]
    public bool manualControl = true;

    [Header("Collision")]
    [Tooltip("Minimum time between two collision reports (seconds).")]
    public float collisionCooldown = 0.5f;
    [Tooltip("Contacts whose normal Y exceeds this value are treated as ground and ignored.")]
    [Range(0f, 1f)] public float groundNormalThreshold = 0.7f;

    // Telemetry (read by RoverCameraStreamer)
    public float CurrentSpeed { get; private set; }
    public float HeadingDeg => transform.eulerAngles.y;

    /// <summary>Raised every time a non-ground collision is registered.</summary>
    public event Action<CollisionReport> OnObstacleHit;

    private Rigidbody rb;
    private float moveInput;
    private float turnInput;
    private float lastHitTime = -999f;
    private readonly List<CollisionReport> pendingCollisions = new List<CollisionReport>();

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.useGravity = true;
        rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
    }

    private void Update()
    {
        if (manualControl)
            ReadKeyboard();
    }

    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;

        // Smooth acceleration / deceleration
        float targetSpeed = Mathf.Clamp(moveInput, -1f, 1f) * maxSpeed;
        CurrentSpeed = Mathf.MoveTowards(CurrentSpeed, targetSpeed, acceleration * dt);

        // Rotation
        float yaw = Mathf.Clamp(turnInput, -1f, 1f) * turnSpeed * dt;
        Quaternion newRotation = rb.rotation * Quaternion.Euler(0f, yaw, 0f);
        rb.MoveRotation(newRotation);

        // Translation along the new heading
        Vector3 forward = newRotation * Vector3.forward;
        rb.MovePosition(rb.position + forward * (CurrentSpeed * dt));
    }

    /// <summary>External control entry point (VLM decision layer). Both values in [-1, 1].</summary>
    public void SetCommand(float move, float turn)
    {
        moveInput = move;
        turnInput = turn;
    }

    /// <summary>Returns the collision reports buffered since the last call and clears the buffer.</summary>
    public CollisionReport[] ConsumeCollisionReports()
    {
        CollisionReport[] reports = pendingCollisions.ToArray();
        pendingCollisions.Clear();
        return reports;
    }

    private void OnCollisionEnter(Collision collision)
    {
        // Ignore ground contacts
        if (collision.contactCount > 0 &&
            collision.GetContact(0).normal.y > groundNormalThreshold)
            return;

        // Throttle repeated reports
        if (Time.time - lastHitTime < collisionCooldown)
            return;
        lastHitTime = Time.time;

        Vector3 point = collision.contactCount > 0
            ? collision.GetContact(0).point
            : transform.position;

        var report = new CollisionReport
        {
            obstacle_name = collision.gameObject.name,
            impact_speed = Mathf.Abs(CurrentSpeed), // MovePosition bodies have no physics velocity, so use the commanded speed
            time = Time.time,
            contact_point = new[] { point.x, point.y, point.z }
        };

        pendingCollisions.Add(report);
        CurrentSpeed = 0f; // stop pushing against the obstacle

        Debug.LogWarning($"[Rover] Collision: {report.obstacle_name} | impact: {report.impact_speed:F2} m/s");
        OnObstacleHit?.Invoke(report);
    }

    private void ReadKeyboard()
    {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return;

        float vertical = 0f, horizontal = 0f;
        if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) vertical += 1f;
        if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) vertical -= 1f;
        if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) horizontal += 1f;
        if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) horizontal -= 1f;
        moveInput = vertical;
        turnInput = horizontal;
#else
        moveInput = Input.GetAxisRaw("Vertical");
        turnInput = Input.GetAxisRaw("Horizontal");
#endif
    }
}

/// <summary>
/// Describes a single obstacle collision. Field names are snake_case on purpose:
/// they are serialized with JsonUtility and must match the backend schema (main.py).
/// </summary>
[Serializable]
public class CollisionReport
{
    public string obstacle_name;
    public float impact_speed;
    public float time;
    public float[] contact_point;
}