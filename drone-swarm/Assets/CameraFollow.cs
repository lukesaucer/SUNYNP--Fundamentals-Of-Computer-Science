using UnityEngine;

/// <summary>
/// Smooth camera follow script for tracking the drone swarm or individual drones.
/// Provides cinematic camera movement with configurable offset and smoothing.
///
/// System Overview:
/// This component creates a "chase camera" effect that follows a target
/// while maintaining a fixed offset. The smoothing creates natural, fluid motion.
///
/// Smoothing Algorithm (Lerp-based):
/// The camera uses linear interpolation to smoothly move toward the desired position:
///   newPos = Lerp(currentPos, targetPos, smoothSpeed × deltaTime)
///
/// This creates an ease-out effect where the camera moves faster when far
/// from the target and slows down as it approaches.
///
/// Example Offsets:
/// - (0, 10, -20): Above and behind (default chase camera)
/// - (0, 50, -50): Far overhead view for swarm overview
/// - (20, 5, 0): Side view for lateral observation
/// - (0, 100, 0): Top-down tactical view
///
/// Usage:
/// 1. Attach to Camera GameObject
/// 2. Assign target (swarm center, specific drone, or any Transform)
/// 3. Adjust offset for desired viewing angle
/// 4. Tune smoothSpeed for responsiveness vs smoothness
///
/// See Also: DroneSwarmManager (provides swarm center for tracking)
/// </summary>
public class CameraFollow : MonoBehaviour
{
    // ============================================================
    // SECTION: Target Configuration
    // Purpose: Define what the camera follows
    // ============================================================

    /// <summary>
    /// Transform to follow. Typically the swarm center or a specific drone.
    /// Assign in Inspector or via script.
    /// </summary>
    public Transform target;

    // ============================================================
    // SECTION: Camera Position
    // Purpose: Configure viewing angle and distance
    // ============================================================

    /// <summary>
    /// Position offset from target (in world space).
    /// X: Left/Right, Y: Up/Down, Z: Forward/Back
    /// Default: (0, 10, -20) = above and behind target
    /// </summary>
    public Vector3 offset = new Vector3(0, 10, -20);

    /// <summary>
    /// Smoothing factor for camera movement.
    /// Higher = more responsive but jerkier.
    /// Lower = smoother but laggier.
    /// Range: 1-20 | Default: 5
    /// </summary>
    public float smoothSpeed = 5f;

    // ============================================================
    // SECTION: Unity Lifecycle
    // Purpose: Update camera position each frame
    // ============================================================

    /// <summary>
    /// Updates camera position after all other objects have moved.
    ///
    /// WHY LateUpdate:
    /// LateUpdate runs after Update(), ensuring the target has finished
    /// moving before we position the camera. This prevents jitter.
    ///
    /// Smoothing Formula:
    /// position = Lerp(current, desired, smoothSpeed × deltaTime)
    /// - At smoothSpeed=5, camera reaches ~99% of target in ~1 second
    /// - deltaTime ensures frame-rate independent smoothing
    /// </summary>
    void LateUpdate()
    {
        if (target != null)
        {
            // Calculate where camera should be
            Vector3 desiredPosition = target.position + offset;

            // Smoothly interpolate to desired position
            // WHY Lerp: Creates natural ease-out motion (fast start, slow finish)
            Vector3 smoothedPosition = Vector3.Lerp(transform.position, desiredPosition, smoothSpeed * Time.deltaTime);
            transform.position = smoothedPosition;

            // Keep camera looking at target for proper framing
            transform.LookAt(target);
        }
    }
}
