using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using System;

namespace DroneController
{
    /// <summary>
    /// Multi-stage target detection and tracking system for individual drones.
    ///
    /// Detection Pipeline:
    ///   ┌──────────────┐    ┌───────────────┐    ┌────────────────┐
    ///   │   SCANNING   │───▶│   DETECTED    │───▶│   CONFIRMED    │
    ///   │ (no target)  │    │ (in radius)   │    │ (close enough) │
    ///   └──────────────┘    └───────────────┘    └────────────────┘
    ///         ▲                    │                     │
    ///         │                    │                     │
    ///         └────────────────────┴─────────────────────┘
    ///                    (target lost / timeout)
    ///
    /// Detection Stages:
    /// 1. SCANNING: Periodic OverlapSphere checks for targets in detectionRadius
    /// 2. DETECTED: Target found, tracking initiated, not yet in attack range
    /// 3. CONFIRMED: Target within confirmationRadius, ready for attack
    ///
    /// Event System:
    /// - OnTargetDetected: Fired when target first enters detection range
    /// - OnTargetConfirmed: Fired when target enters confirmation range
    /// - OnTargetLost: Fired when target not visible for 10+ seconds
    ///
    /// Dependencies:
    /// - Optional DroneAIController for automatic navigation to target
    /// - Uses Physics.OverlapSphere for target detection
    ///
    /// See Also: DroneExplosionController (attack execution), DroneMissionSystem (state machine)
    /// </summary>
    public class DroneTargetTracker : MonoBehaviour
    {
        // ============================================================
        // SECTION: Target Detection Configuration
        // Purpose: Define what to detect and detection ranges
        // ============================================================

        /// <summary>
        /// Tag to search for (typically enemy vehicles).
        /// Must match tag assigned to target GameObjects.
        /// </summary>
        [Header("Target Settings")]
        public string targetTag = "LeopardTank";

        /// <summary>
        /// LayerMask for Physics.OverlapSphere detection.
        /// WHY: Layermask filtering reduces false positives and improves performance.
        /// </summary>
        public LayerMask targetLayer;

        /// <summary>
        /// Maximum range for initial target detection.
        /// Targets beyond this range are not detected.
        /// Range: 50-200 | Default: 100m
        /// </summary>
        public float detectionRadius = 100f;

        /// <summary>
        /// Distance at which target is confirmed for attack.
        /// WHY: Confirmation prevents attacking distant targets prematurely.
        /// Range: 10-50 | Default: 30m
        /// </summary>
        public float confirmationRadius = 30f;

        /// <summary>
        /// Interval between target scan operations (seconds).
        /// Lower = more responsive but higher CPU cost.
        /// Range: 0.1-1.0 | Default: 0.2s
        /// </summary>
        public float trackingUpdateRate = 0.2f;

        // ============================================================
        // SECTION: Sensor Configuration
        // Purpose: Control sensor field of view and line-of-sight
        // ============================================================

        /// <summary>
        /// Horizontal field of view angle for target detection (degrees).
        /// 360 = omnidirectional detection, 90 = forward-facing cone.
        /// Range: 30-360 | Default: 360°
        /// </summary>
        [Header("Sensor Settings")]
        public float fieldOfView = 360f;

        /// <summary>
        /// Transform origin for FOV calculations. Defaults to drone transform.
        /// </summary>
        public Transform sensorOrigin;

        /// <summary>
        /// If true, raycast to target must be unobstructed.
        /// WHY: False allows detection through obstacles (simplified gameplay).
        /// </summary>
        public bool requireLineOfSight = false;

        // ============================================================
        // SECTION: Runtime Status (Read-Only)
        // Purpose: Expose current tracking state for other systems
        // ============================================================

        /// <summary>True when a target is within detection radius.</summary>
        [Header("Status")]
        public bool targetDetected = false;

        /// <summary>True when target is within confirmation radius (attack-ready).</summary>
        public bool targetConfirmed = false;

        /// <summary>True when target is currently visible (within FOV, LOS if required).</summary>
        public bool targetVisible = false;

        /// <summary>Current distance to tracked target (MaxValue if no target).</summary>
        public float distanceToTarget = float.MaxValue;

        /// <summary>Last known world position of target (for pursuit after LOS lost).</summary>
        public Vector3 lastKnownTargetPosition;

        // ============================================================
        // SECTION: Event System
        // Purpose: Notify other systems of target state changes
        // ============================================================

        /// <summary>Delegate signature for target events.</summary>
        public delegate void TargetEventHandler(Transform target, Vector3 position);

        /// <summary>Fired when target first detected (enters detection radius).</summary>
        public event TargetEventHandler OnTargetDetected;

        /// <summary>Fired when target lost (not visible for 10+ seconds).</summary>
        public event TargetEventHandler OnTargetLost;

        /// <summary>Fired when target confirmed (enters confirmation radius).</summary>
        public event TargetEventHandler OnTargetConfirmed;

        // ============================================================
        // SECTION: Runtime State
        // ============================================================

        /// <summary>Currently tracked target transform.</summary>
        private Transform _currentTarget;

        /// <summary>Time since target was last visible (for timeout detection).</summary>
        private float timeSinceLastVisible = 0f;

        /// <summary>Reference to AI controller for navigation.</summary>
        private DroneAIController aiController;

        /// <summary>Temporary list of potential targets found during scan.</summary>
        private List<Transform> potentialTargets = new List<Transform>();

        /// <summary>Public accessor for current target.</summary>
        public Transform currentTarget { get { return _currentTarget; } }
        
        private void Start()
        {
            aiController = GetComponent<DroneAIController>();
            
            if (sensorOrigin == null)
                sensorOrigin = transform;
                
            // Start the target detection coroutine
            StartCoroutine(ScanForTargets());
            
            // Log the layers we're looking for
            Debug.Log($"DroneTargetTracker initialized. Looking for tag: {targetTag}, Layer mask: {targetLayer.value}");
            
            // Find all objects with the target tag to verify they exist
            GameObject[] potentialTargetObjects = GameObject.FindGameObjectsWithTag(targetTag);
            Debug.Log($"Found {potentialTargetObjects.Length} objects with tag {targetTag} in the scene");
            
            foreach (GameObject obj in potentialTargetObjects)
            {
                Debug.Log($"Potential target: {obj.name}, Layer: {LayerMask.LayerToName(obj.layer)}, " +
                          $"Is layer in mask: {((1 << obj.layer) & targetLayer.value) != 0}, " +
                          $"Distance: {Vector3.Distance(transform.position, obj.transform.position)}");
            }
        }
        
        private void Update()
        {
            if (_currentTarget != null)
            {
                // Update target visibility and distance
                CheckTargetVisibility();
                
                // Track time since last visible
                if (!targetVisible)
                {
                    timeSinceLastVisible += Time.deltaTime;
                    
                    // If we've lost the target for too long, clear it
                    if (timeSinceLastVisible > 10f)
                    {
                        LoseTarget();
                    }
                }
                else
                {
                    timeSinceLastVisible = 0f;
                    lastKnownTargetPosition = _currentTarget.position;
                    
                    // Check for confirmation when in range
                    if (targetDetected && !targetConfirmed && distanceToTarget <= confirmationRadius)
                    {
                        ConfirmTarget();
                    }
                }
                
                // Log target status every few seconds
                if (Time.frameCount % 60 == 0)
                {
                    Debug.Log($"Target tracking: Detected={targetDetected}, Confirmed={targetConfirmed}, " +
                              $"Visible={targetVisible}, Distance={distanceToTarget:F1}m");
                }
            }
            else
            {
                // Reset status if no target
                targetDetected = false;
                targetConfirmed = false;
                targetVisible = false;
                distanceToTarget = float.MaxValue;
                
                // Perform extra scan if no target
                if (Time.frameCount % 120 == 0)
                {
                    ScanArea();
                }
            }
        }
        
        private IEnumerator ScanForTargets()
        {
            while (true)
            {
                // Scan regardless of whether we have a target
                ScanArea();
                
                // Wait before the next scan
                yield return new WaitForSeconds(trackingUpdateRate);
            }
        }
        
        private void ScanArea()
        {
            potentialTargets.Clear();
            
            // Find all potential targets in radius
            Collider[] nearbyObjects = Physics.OverlapSphere(transform.position, detectionRadius, targetLayer);
            
            Debug.Log($"ScanArea found {nearbyObjects.Length} objects in targetLayer within radius {detectionRadius}");
            
            foreach (Collider col in nearbyObjects)
            {
                if (col.CompareTag(targetTag))
                {
                    potentialTargets.Add(col.transform);
                    Debug.Log($"Added potential target: {col.name} at distance {Vector3.Distance(transform.position, col.transform.position):F1}m");
                }
                else
                {
                    Debug.Log($"Found object in layer but wrong tag: {col.name}, Tag: {col.tag}");
                }
            }
            
            // Sort by distance
            potentialTargets.Sort((a, b) => 
                Vector3.Distance(transform.position, a.position).CompareTo(
                Vector3.Distance(transform.position, b.position)));
                
            // Take the closest valid target
            foreach (Transform target in potentialTargets)
            {
                if (IsTargetValid(target))
                {
                    SetTarget(target);
                    break;
                }
            }
        }
        
        private bool IsTargetValid(Transform target)
        {
            if (target == null) return false;
            
            Vector3 directionToTarget = target.position - sensorOrigin.position;
            float angle = Vector3.Angle(sensorOrigin.forward, directionToTarget);
            
            // Check if target is within FOV
            if (angle > fieldOfView * 0.5f)
            {
                Debug.Log($"Target {target.name} is outside FOV: angle {angle} > {fieldOfView * 0.5f}");
                return false;
            }
                
            // Check line of sight if required
            if (requireLineOfSight)
            {
                if (Physics.Raycast(sensorOrigin.position, directionToTarget.normalized, 
                    out RaycastHit hit, directionToTarget.magnitude))
                {
                    // If we hit something that isn't the target, line of sight is blocked
                    if (!hit.transform.CompareTag(targetTag))
                    {
                        Debug.Log($"Line of sight to {target.name} blocked by {hit.transform.name}");
                        return false;
                    }
                }
            }
            
            return true;
        }
        
        private void CheckTargetVisibility()
        {
            if (_currentTarget == null)
            {
                targetVisible = false;
                return;
            }
            
            distanceToTarget = Vector3.Distance(transform.position, _currentTarget.position);
            
            // Check if target is within field of view
            Vector3 directionToTarget = _currentTarget.position - sensorOrigin.position;
            float angle = Vector3.Angle(sensorOrigin.forward, directionToTarget);
            
            if (angle <= fieldOfView * 0.5f)
            {
                // Check line of sight
                if (!requireLineOfSight)
                {
                    targetVisible = true;
                }
                else
                {
                    if (Physics.Raycast(sensorOrigin.position, directionToTarget.normalized, 
                        out RaycastHit hit, directionToTarget.magnitude))
                    {
                        // Target is visible if ray hits the target
                        targetVisible = hit.transform.CompareTag(targetTag);
                    }
                    else
                    {
                        // No obstacles, target is visible
                        targetVisible = true;
                    }
                }
            }
            else
            {
                targetVisible = false;
            }
        }
        
        private void SetTarget(Transform target)
        {
            if (_currentTarget == target)
                return;
                
            _currentTarget = target;
            lastKnownTargetPosition = _currentTarget.position;
            targetDetected = true;
            targetVisible = true;
            timeSinceLastVisible = 0f;
            
            Debug.Log($"TARGET DETECTED: {target.name} at {target.position}");
            
            // Notify listeners
            OnTargetDetected?.Invoke(_currentTarget, lastKnownTargetPosition);
            
            // Set the AI controller to move toward the target
            if (aiController != null)
            {
                aiController.SetTarget(_currentTarget);
            }
        }
        
        private void ConfirmTarget()
        {
            targetConfirmed = true;
            Debug.Log($"TARGET CONFIRMED: {_currentTarget.name} at position {_currentTarget.position}");
            OnTargetConfirmed?.Invoke(_currentTarget, _currentTarget.position);
        }
        
        private void LoseTarget()
        {
            if (_currentTarget != null)
            {
                Debug.Log($"Target lost: {_currentTarget.name}. Last seen at {lastKnownTargetPosition}");
                OnTargetLost?.Invoke(_currentTarget, lastKnownTargetPosition);
            }
            
            _currentTarget = null;
            targetDetected = false;
            targetConfirmed = false;
            targetVisible = false;
        }
        
        // Method to handle manual assignment of target
        public void AssignTarget(Transform target)
        {
            if (target != null)
            {
                Debug.Log($"Manually assigning target: {target.name}");
                SetTarget(target);
            }
        }
        
        private void OnDrawGizmosSelected()
        {
            if (!sensorOrigin) return;
            
            // Draw detection radius
            Gizmos.color = new Color(0, 1, 0, 0.1f);
            Gizmos.DrawWireSphere(transform.position, detectionRadius);
            
            // Draw confirmation radius
            Gizmos.color = new Color(1, 0.5f, 0, 0.2f);
            Gizmos.DrawWireSphere(transform.position, confirmationRadius);
            
            // Draw field of view
            Gizmos.color = new Color(0, 0.5f, 1, 0.3f);
            Vector3 fovLine1 = Quaternion.AngleAxis(fieldOfView * 0.5f, Vector3.up) * sensorOrigin.forward;
            Vector3 fovLine2 = Quaternion.AngleAxis(-fieldOfView * 0.5f, Vector3.up) * sensorOrigin.forward;
            
            Gizmos.DrawRay(sensorOrigin.position, fovLine1 * detectionRadius);
            Gizmos.DrawRay(sensorOrigin.position, fovLine2 * detectionRadius);
            
            // Draw last known position if we have a target
            if (targetDetected)
            {
                Gizmos.color = targetVisible ? Color.green : Color.yellow;
                Gizmos.DrawSphere(lastKnownTargetPosition, 1f);
                
                if (targetVisible && _currentTarget)
                {
                    Gizmos.color = targetConfirmed ? Color.red : Color.yellow;
                    Gizmos.DrawLine(sensorOrigin.position, _currentTarget.position);
                }
            }
        }
    }
}