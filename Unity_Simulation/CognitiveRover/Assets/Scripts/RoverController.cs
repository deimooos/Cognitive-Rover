using System;
using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// Moves the rover with Rigidbody.MovePosition/MoveRotation and reports obstacle collisions.
[RequireComponent(typeof(Rigidbody))]
public class RoverController : MonoBehaviour
{
    [Header("Movement")]
    public float maxSpeed = 4f;          // m/s
    public float acceleration = 6f;      // m/s^2
    public float turnSpeed = 90f;        // degrees per second

    [Header("Control")]
    public bool manualControl = true;    // false: commands come from SetCommand()

    [Header("Collision")]
    public float collisionCooldown = 0.5f;
    [Range(0f, 1f)] public float groundNormalThreshold = 0.7f; // contact normal.y above this = ground

    public float CurrentSpeed { get; private set; }
    public float HeadingDeg => transform.eulerAngles.y;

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

        float targetSpeed = Mathf.Clamp(moveInput, -1f, 1f) * maxSpeed;
        CurrentSpeed = Mathf.MoveTowards(CurrentSpeed, targetSpeed, acceleration * dt);

        float yaw = Mathf.Clamp(turnInput, -1f, 1f) * turnSpeed * dt;
        Quaternion newRotation = rb.rotation * Quaternion.Euler(0f, yaw, 0f);
        rb.MoveRotation(newRotation);

        rb.MovePosition(rb.position + newRotation * Vector3.forward * (CurrentSpeed * dt));
    }

    // Both values are expected in [-1, 1].
    public void SetCommand(float move, float turn)
    {
        moveInput = move;
        turnInput = turn;
    }

    // Returns the collisions buffered since the last call and clears the buffer.
    public CollisionReport[] ConsumeCollisionReports()
    {
        CollisionReport[] reports = pendingCollisions.ToArray();
        pendingCollisions.Clear();
        return reports;
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (collision.contactCount > 0 &&
            collision.GetContact(0).normal.y > groundNormalThreshold)
            return;

        if (Time.time - lastHitTime < collisionCooldown)
            return;
        lastHitTime = Time.time;

        Vector3 point = collision.contactCount > 0
            ? collision.GetContact(0).point
            : transform.position;

        var report = new CollisionReport
        {
            obstacle_name = collision.gameObject.name,
            // MovePosition does not produce a physics velocity, so relativeVelocity stays near 0.
            impact_speed = Mathf.Abs(CurrentSpeed),
            time = Time.time,
            contact_point = new[] { point.x, point.y, point.z }
        };

        pendingCollisions.Add(report);
        CurrentSpeed = 0f;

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

// Field names are snake_case so JsonUtility output matches the Pydantic models in main.py.
[Serializable]
public class CollisionReport
{
    public string obstacle_name;
    public float impact_speed;
    public float time;
    public float[] contact_point;
}