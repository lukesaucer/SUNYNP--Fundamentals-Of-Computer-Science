using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using DroneController;

/// <summary>
/// Add this script to your DroneSwarmManager GameObject to improve coordination between drones.
/// This component monitors all drones and ensures proper target sharing.
/// </summary>
public class DroneSwarmCoordinator : MonoBehaviour
{
    [Header("Coordination Settings")]
    public float coordinationInterval = 1.0f;
    public float globalBroadcastInterval = 5.0f;
    public bool enableEmergencyRecall = true;
    
    [Header("Target Tracking")]
    public string targetTag = "LeopardTank";
    public Transform currentTarget;
    public bool targetDetected = false;
    public Vector3 lastKnownPosition;
    
    [Header("Debug")]
    public bool verboseLogging = true;
    public bool visualizeTargets = true;
    
    // Internal tracking
    private List<GameObject> activeDrones = new List<GameObject>();
    private GameObject targetIndicator;
    private float lastBroadcastTime = 0f;
    private bool broadcastInProgress = false;
    
    void Start()
    {
        // Setup target indicator
        if (visualizeTargets)
        {
            CreateTargetIndicator();
        }
        
        // Start coordination routine
        StartCoroutine(CoordinateDrones());
        
        // Start global broadcast routine
        StartCoroutine(GlobalBroadcastRoutine());
        
        Debug.Log("DroneSwarmCoordinator initialized and monitoring swarm");
    }
    
    void Update()
    {
        // Update drone list and status
        if (Time.frameCount % 60 == 0)
        {
            UpdateDroneList();
        }
        
        // Update target detection status
        CheckForTargetDetection();
        
        // Update target indicator
        UpdateTargetIndicator();
    }
    
    /// <summary>
    /// Checks if any drone has detected the target
    /// </summary>
    private void CheckForTargetDetection()
    {
        // If we already have a target, check if it's still valid
        if (targetDetected && currentTarget != null)
        {
            lastKnownPosition = currentTarget.position;
            return;
        }
        
        // Otherwise look for target from drones
        foreach (GameObject drone in activeDrones)
        {
            if (drone == null) continue;
            
            DroneTargetTracker tracker = drone.GetComponent<DroneTargetTracker>();
            if (tracker != null && tracker.targetDetected && tracker.currentTarget != null)
            {
                // Found a target
                currentTarget = tracker.currentTarget;
                lastKnownPosition = tracker.lastKnownTargetPosition;
                targetDetected = true;
                
                if (verboseLogging)
                {
                    Debug.Log($"Coordinator detected target from drone {drone.name}: {currentTarget.name}");
                }
                
                // Trigger immediate broadcast
                if (!broadcastInProgress)
                {
                    StartCoroutine(BroadcastTargetToAllDrones());
                }
                
                return;
            }
        }
        
        // If we reach here, no target is currently detected
        if (targetDetected)
        {
            Debug.Log("Target lost by all drones");
            targetDetected = false;
        }
    }
    
    /// <summary>
    /// Updates the list of active drones
    /// </summary>
    private void UpdateDroneList()
    {
        // Clear old list
        activeDrones.Clear();
        
        // Find all drones in the scene
        DroneIdentifier[] identifiers = FindObjectsOfType<DroneIdentifier>();
        foreach (DroneIdentifier identifier in identifiers)
        {
            if (identifier != null && identifier.gameObject.activeInHierarchy)
            {
                activeDrones.Add(identifier.gameObject);
            }
        }
        
        if (verboseLogging && Time.frameCount % 300 == 0)
        {
            Debug.Log($"Coordinator tracking {activeDrones.Count} active drones");
        }
    }
    
    /// <summary>
    /// Main coordination routine
    /// </summary>
    private IEnumerator CoordinateDrones()
    {
        while (true)
        {
            yield return new WaitForSeconds(coordinationInterval);
            
            // Skip if no target detected
            if (!targetDetected) continue;
            
            // Count drones in each state
            int attacking = 0, pursuing = 0, searching = 0, idle = 0, returning = 0, disabled = 0;
            
            foreach (GameObject drone in activeDrones)
            {
                if (drone == null) continue;
                
                DroneMissionSystem mission = drone.GetComponent<DroneMissionSystem>();
                if (mission != null)
                {
                    switch (mission.currentState)
                    {
                        case DroneMissionState.Attacking: attacking++; break;
                        case DroneMissionState.Pursuing: pursuing++; break;
                        case DroneMissionState.Patrolling:
                        case DroneMissionState.Searching: searching++; break;
                        case DroneMissionState.Idle: idle++; break;
                        case DroneMissionState.Returning: returning++; break;
                        case DroneMissionState.Disabled: disabled++; break;
                    }
                }
            }
            
            // Log status
            if (verboseLogging && Time.frameCount % 120 == 0)
            {
                Debug.Log($"Drone status: Attacking={attacking}, Pursuing={pursuing}, " +
                          $"Searching={searching}, Idle={idle}, Returning={returning}, Disabled={disabled}");
            }
            
            // If target is detected but no drones are attacking, something's wrong
            if (targetDetected && attacking == 0 && pursuing == 0 && activeDrones.Count > 0)
            {
                Debug.LogWarning("Target detected but no drones attacking or pursuing! Triggering global broadcast");
                
                // Force global broadcast
                if (!broadcastInProgress)
                {
                    StartCoroutine(BroadcastTargetToAllDrones(true));
                }
            }
        }
    }
    
    /// <summary>
    /// Broadcasts target info to all drones periodically
    /// </summary>
    private IEnumerator GlobalBroadcastRoutine()
    {
        while (true)
        {
            yield return new WaitForSeconds(globalBroadcastInterval);
            
            // Only broadcast if target is detected
            if (targetDetected && currentTarget != null && !broadcastInProgress)
            {
                StartCoroutine(BroadcastTargetToAllDrones());
            }
        }
    }
    
    /// <summary>
    /// Broadcasts target information to all drones
    /// </summary>
    private IEnumerator BroadcastTargetToAllDrones(bool emergency = false)
    {
        if (!targetDetected || currentTarget == null)
        {
            yield break;
        }
        
        broadcastInProgress = true;
        
        Debug.Log($"Broadcasting target to all drones: {currentTarget.name} at {lastKnownPosition}");
        
        // Update drone list first
        UpdateDroneList();
        
        // Create a copy to prevent modification issues
        List<GameObject> dronesSnapshot = new List<GameObject>(activeDrones);
        
        // Sort drones by distance to target
        dronesSnapshot.Sort((a, b) => 
            Vector3.Distance(a.transform.position, lastKnownPosition).CompareTo(
            Vector3.Distance(b.transform.position, lastKnownPosition)));
        
        // First pass: Assign the target to all drones
        foreach (GameObject drone in dronesSnapshot)
        {
            if (drone == null) continue;
            
            DroneTargetTracker tracker = drone.GetComponent<DroneTargetTracker>();
            if (tracker != null)
            {
                tracker.AssignTarget(currentTarget);
                
                // Give a small delay for stability
                yield return new WaitForSeconds(0.05f);
            }
        }
        
        // Second pass: Update mission states
        int attackOrderCount = 0;
        foreach (GameObject drone in dronesSnapshot)
        {
            if (drone == null) continue;
            
            DroneMissionSystem mission = drone.GetComponent<DroneMissionSystem>();
            if (mission == null) continue;
            
            // Skip drones that are already attacking or disabled
            if (mission.currentState == DroneMissionState.Attacking ||
                mission.currentState == DroneMissionState.Disabled)
            {
                continue;
            }
            
            // Determine whether to attack or pursue based on distance
            float distance = Vector3.Distance(drone.transform.position, lastKnownPosition);
            if (distance < 75f || emergency) // Close drones or emergency
            {
                mission.ForceAttackTarget(currentTarget);
                attackOrderCount++;
            }
            else if (mission.currentState != DroneMissionState.Pursuing &&
                     mission.currentState != DroneMissionState.Returning)
            {
                mission.ChangeState(DroneMissionState.Pursuing);
            }
            
            // Short delay between each drone to prevent flooding
            yield return new WaitForSeconds(0.1f);
        }
        
        Debug.Log($"Finished broadcast: Ordered {attackOrderCount} drones to attack target");
        
        // Update last broadcast time
        lastBroadcastTime = Time.time;
        broadcastInProgress = false;
    }
    
    /// <summary>
    /// Creates a visual indicator for the target
    /// </summary>
    private void CreateTargetIndicator()
    {
        // Create a new game object
        targetIndicator = new GameObject("TargetIndicator");
        
        // Create visual elements
        GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        sphere.transform.SetParent(targetIndicator.transform);
        sphere.transform.localScale = Vector3.one * 3f;
        
        // Set material
        Renderer renderer = sphere.GetComponent<Renderer>();
        if (renderer != null)
        {
            renderer.material = new Material(Shader.Find("Standard"));
            renderer.material.color = Color.red;
            renderer.material.EnableKeyword("_EMISSION");
            renderer.material.SetColor("_EmissionColor", Color.red * 3f);
        }
        
        // Add light
        Light light = targetIndicator.AddComponent<Light>();
        light.color = Color.red;
        light.intensity = 3f;
        light.range = 15f;
        
        // Hide initially
        targetIndicator.SetActive(false);
    }
    
    /// <summary>
    /// Updates the target indicator position and visibility
    /// </summary>
    private void UpdateTargetIndicator()
    {
        if (targetIndicator == null || !visualizeTargets)
            return;
        
        // Show/hide based on target detection
        targetIndicator.SetActive(targetDetected);
        
        // Update position
        if (targetDetected)
        {
            Vector3 indicatorPos = lastKnownPosition;
            indicatorPos.y += 5f; // Float above target
            targetIndicator.transform.position = indicatorPos;
            
            // Animate
            targetIndicator.transform.Rotate(Vector3.up, 180f * Time.deltaTime);
            
            // Pulse scale
            float pulse = 1f + 0.2f * Mathf.Sin(Time.time * 5f);
            targetIndicator.transform.localScale = Vector3.one * pulse;
        }
    }
    
    /// <summary>
    /// Force all drones to attack the current target
    /// </summary>
    public void ForceAllDronesToAttack()
    {
        if (!targetDetected || currentTarget == null)
        {
            Debug.LogWarning("Cannot force attack - no target detected");
            return;
        }
        
        Debug.Log("Forcing ALL drones to attack target!");
        StartCoroutine(BroadcastTargetToAllDrones(true));
    }
    
    void OnDrawGizmos()
    {
        if (Application.isPlaying && targetDetected && currentTarget != null)
        {
            // Draw target position
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(lastKnownPosition, 10f);
            
            // Draw lines to all attacking drones
            foreach (GameObject drone in activeDrones)
            {
                if (drone == null) continue;
                
                DroneMissionSystem mission = drone.GetComponent<DroneMissionSystem>();
                if (mission != null && mission.currentState == DroneMissionState.Attacking)
                {
                    Gizmos.DrawLine(drone.transform.position, lastKnownPosition);
                }
            }
        }
    }
}
