using UnityEngine;
using DroneController;

/// <summary>
/// Attach this script to your tank to detect drone collisions and force explosion.
/// This provides an additional method for triggering drone explosions.
/// </summary>
public class TankDroneDetector : MonoBehaviour
{
    public bool logCollisions = true;
    
    private void Start()
    {
        Debug.Log($"TankDroneDetector active on {gameObject.name}");
        
        // Verify this object has the correct tag
        if (!gameObject.CompareTag("LeopardTank"))
        {
            Debug.LogWarning($"WARNING: {gameObject.name} does not have the 'LeopardTank' tag! This may prevent proper drone targeting.");
        }
    }
    
    private void OnCollisionEnter(Collision collision)
    {
        if (logCollisions)
        {
            Debug.Log($"Tank collision with: {collision.gameObject.name}");
        }
        
        // Try to find a drone explosion controller on the colliding object
        DroneExplosionController droneExplosion = collision.gameObject.GetComponent<DroneExplosionController>();
        if (droneExplosion != null)
        {
            Debug.Log($"Collision with drone {collision.gameObject.name} detected - triggering explosion!");
            droneExplosion.Explode();
        }
        else
        {
            // Check if it's a parent of the colliding object (in case the collider is on a child object)
            droneExplosion = collision.gameObject.GetComponentInParent<DroneExplosionController>();
            if (droneExplosion != null)
            {
                Debug.Log($"Collision with drone parent {droneExplosion.gameObject.name} detected - triggering explosion!");
                droneExplosion.Explode();
            }
        }
    }
    
    // Alternative detection using triggers if you prefer using trigger colliders
    private void OnTriggerEnter(Collider other)
    {
        if (logCollisions)
        {
            Debug.Log($"Tank trigger entered by: {other.gameObject.name}");
        }
        
        // Look for a drone on this object or its parent
        DroneExplosionController droneExplosion = other.GetComponent<DroneExplosionController>();
        if (droneExplosion == null)
        {
            droneExplosion = other.GetComponentInParent<DroneExplosionController>();
        }
        
        if (droneExplosion != null)
        {
            Debug.Log($"Trigger entered by drone {droneExplosion.gameObject.name} - triggering explosion!");
            droneExplosion.Explode();
        }
    }
}