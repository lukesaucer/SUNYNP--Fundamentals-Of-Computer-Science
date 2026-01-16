using UnityEngine;
using DroneController;

/// <summary>
/// Add this script to your drone to force detection and explosion when near a tank.
/// This acts as a fallback in case the standard detection system fails.
/// </summary>
public class ForceTankDetection : MonoBehaviour
{
    public float detectionDistance = 15f;
    public float explosionDistance = 5f;
    public string tankTag = "LeopardTank";
    public bool logDebugInfo = true;
    
    private DroneTargetTracker targetTracker;
    private DroneMissionSystem missionSystem;
    private DroneExplosionController explosionController;
    
    void Start()
    {
        // Get all necessary components
        targetTracker = GetComponent<DroneTargetTracker>();
        missionSystem = GetComponent<DroneMissionSystem>();
        explosionController = GetComponent<DroneExplosionController>();
        
        Debug.Log("ForceTankDetection script active!");
        
        if (targetTracker == null)
            Debug.LogError("Missing DroneTargetTracker component!");
        if (missionSystem == null)
            Debug.LogError("Missing DroneMissionSystem component!");
        if (explosionController == null)
            Debug.LogError("Missing DroneExplosionController component!");
    }
    
    void Update()
    {
        // Find all tanks by tag
        GameObject[] tanks = GameObject.FindGameObjectsWithTag(tankTag);
        
        if (tanks.Length == 0 && logDebugInfo && Time.frameCount % 300 == 0)
        {
            Debug.LogWarning($"No objects with tag {tankTag} found in scene!");
        }
        
        foreach (GameObject tank in tanks)
        {
            float distance = Vector3.Distance(transform.position, tank.transform.position);
            
            // Log distance periodically
            if (logDebugInfo && Time.frameCount % 60 == 0)
            {
                Debug.Log($"Distance to tank: {distance:F1}m");
            }
            
            // Force detection when close enough
            if (distance < detectionDistance)
            {
                if (logDebugInfo)
                {
                    Debug.Log($"Within detection range! Distance: {distance:F1}m < {detectionDistance}m");
                }
                
                // Force target setting
                if (targetTracker != null)
                {
                    targetTracker.AssignTarget(tank.transform);
                    
                    if (logDebugInfo && Time.frameCount % 30 == 0)
                    {
                        Debug.Log("Manually assigned tank as target");
                    }
                }
                
                // Force attack state
                if (missionSystem != null && missionSystem.currentState != DroneMissionState.Attacking)
                {
                    missionSystem.ChangeState(DroneMissionState.Attacking);
                    Debug.Log("Forced attack state");
                }
                
                // Set explosion target
                if (explosionController != null)
                {
                    explosionController.targetToExplodeAt = tank.transform;
                    explosionController.explodeOnTargetReach = true;
                    
                    if (logDebugInfo && Time.frameCount % 30 == 0)
                    {
                        Debug.Log("Set explosion target");
                    }
                }
                
                // Force explosion if very close
                if (distance < explosionDistance && explosionController != null)
                {
                    Debug.Log($"Very close to tank ({distance:F1}m) - Forcing explosion!");
                    explosionController.Explode();
                    
                    // Destroy this component to prevent further checks
                    Destroy(this);
                    return;
                }
            }
        }
        
        // Test explosion with keyboard input
        if (Input.GetKeyDown(KeyCode.E) && explosionController != null)
        {
            Debug.Log("E key pressed - testing explosion function");
            explosionController.Explode();
            
            // Destroy this component after manual explosion
            Destroy(this);
        }
    }
}