using UnityEngine;

namespace DroneController
{
    [RequireComponent(typeof(Rigidbody))]
    public class DroneMovement : MonoBehaviour
    {
        [Header("Project References:")]
        [SerializeField] private DroneMovementData _droneMovementData = default;
        [Header("Local References:")]
        [SerializeField] private Transform _droneObject = default;

        // Component references.
        private Rigidbody _rigidbody = default;
        
        // Calculation values.
        private Vector3 _smoothDampToStopVelocity = default;
        private float _currentRollAmount = default;
        private float _currentRollAmountVelocity = default;
        private float _currentPitchAmount = default;
        private float _currentPitchAmountVelocity = default;
        private float _currentYRotation = default;
        private float _targetYRotation = default;
        private float _targetYRotationVelocity = default;
        private float _currentUpForce = default;
        
        // Input values - default to 0
        private float _throttleInput = 0f;
        private float _rollInput = 0f;
        private float _yawInput = 0f;
        private float _pitchInput = 0f;
        private bool _isInputIdle = true;

        // Public properties.
        public float CurrentYRotation { get { return _currentYRotation; } }
        public Vector3 Velocity { get { return _rigidbody != null ? _rigidbody.linearVelocity : Vector3.zero; } }

        protected virtual void Awake()
        {
            // Get and validate the Rigidbody component
            _rigidbody = GetComponent<Rigidbody>();
            if (_rigidbody == null)
            {
                Debug.LogError("Rigidbody component not found on " + gameObject.name);
                enabled = false;
                return;
            }
            
            // Validate ScriptableObject
            if (_droneMovementData == null)
            {
                Debug.LogError("DroneMovementData not assigned to " + gameObject.name);
                enabled = false;
                return;
            }
        }

        protected virtual void Start()
        {
            SetStartingRotation();
            TryGetInputManagerReference();
        }
        
        protected virtual void Update()
        {
            // Update input values from InputManager if available
            UpdateInputValues();
        }

        protected virtual void FixedUpdate()
        {
            if (_rigidbody == null || _droneMovementData == null) return;
            
            ClampingSpeedValues();

            // Use directly stored input values instead of accessing InputManager
            ThrottleForce(_throttleInput);
            RollForce(_rollInput);
            YawForce(_yawInput);
            PitchForce(_pitchInput);

            ApplyForces();
        }
        
        // Safely try to get InputManager reference and subscribe to its events
        private void TryGetInputManagerReference()
        {
            // If we find the input manager in the scene
            if (InputManager.Instance != null)
            {
                Debug.Log("InputManager found, using player input");
            }
            else
            {
                Debug.Log("No InputManager found, drone will use AI control or external input");
            }
        }
        
        // Update stored input values from InputManager if available
        private void UpdateInputValues()
        {
            if (InputManager.Instance != null)
            {
                _throttleInput = InputManager.Instance.ThrottleInput;
                _rollInput = InputManager.Instance.RollInput;
                _yawInput = InputManager.Instance.YawInput;
                _pitchInput = InputManager.Instance.PitchInput;
                _isInputIdle = InputManager.Instance.IsInputIdle();
            }
            else
            {
                // Default to no input if InputManager is not available
                // AI controllers should directly call the force methods
                _throttleInput = 0f;
                _rollInput = 0f;
                _yawInput = 0f;
                _pitchInput = 0f;
                _isInputIdle = true;
            }
        }

        /// <summary>
        /// Fixes the starting rotation, sets the wanted and current rotation in the
        /// code so drone doesnt start with rotation of (0,0,0).
        /// </summary>
        private void SetStartingRotation()
        {
            _targetYRotation = transform.eulerAngles.y;
            _currentYRotation = transform.eulerAngles.y;
        }

        /// <summary>
        /// Applying upForce for hovering and keeping the drone in the air.
        /// Handles rotation and applies it here.
        /// Handles tilt values and applies it too.
        /// </summary>
        public void ApplyForces()
        {
            if (_rigidbody == null) return;
            
            _rigidbody.AddRelativeForce(Vector3.up * _currentUpForce);
            _rigidbody.rotation = Quaternion.Euler(new Vector3(0, _currentYRotation, 0));
            _rigidbody.angularVelocity = Vector3.zero;
            
            if (_droneObject != null)
            {
                _droneObject.localRotation = Quaternion.Euler(new Vector3(_currentPitchAmount, 0, -_currentRollAmount));
            }
        }

        /// <summary>
        /// Clamping speed values determined on what input is pressed
        /// </summary>
        public void ClampingSpeedValues()
        {
            if (_rigidbody == null || _droneMovementData == null) return;
            
            // Make sure the MaximumPitchSpeed is valid to avoid NaN values
            if (_droneMovementData.MaximumPitchSpeed <= 0)
            {
                _droneMovementData.MaximumPitchSpeed = 0.01f;
            }
            
            // Clamp the drone's velocity
            _rigidbody.linearVelocity = Vector3.ClampMagnitude(
                _rigidbody.linearVelocity, 
                Mathf.Lerp(_rigidbody.linearVelocity.magnitude, _droneMovementData.MaximumPitchSpeed, Time.deltaTime * 5f)
            );
            
            // Use stored _isInputIdle value instead of accessing InputManager directly
            if (_isInputIdle)
            {
                _rigidbody.linearVelocity = Vector3.SmoothDamp(
                    _rigidbody.linearVelocity, 
                    Vector3.zero, 
                    ref _smoothDampToStopVelocity, 
                    _droneMovementData.SlowDownTime
                );
            }
        }

        /// <summary>
        /// Handling up/down movement and applying needed force.
        /// </summary>
        public void ThrottleForce(float throttleInput)
        {
            if (_rigidbody == null || _droneMovementData == null) return;
            
            float forceValue;
            if (throttleInput > 0)
                forceValue = _droneMovementData.UpwardMovementForce;
            else if (throttleInput < 0)
                forceValue = _droneMovementData.DownwardMovementForce;
            else
                forceValue = 0f;
                
            _currentUpForce = _rigidbody.mass * 9.81f + throttleInput * forceValue;
        }

        /// <summary>
        /// Handling left/right movement and applying forces, also handling the tilts
        /// </summary>
        public void RollForce(float rollInput)
        {
            if (_rigidbody == null || _droneMovementData == null) return;
            
            _rigidbody.AddRelativeForce(Vector3.right * rollInput * _droneMovementData.SidewardMovementForce);
            _currentRollAmount = Mathf.SmoothDamp(
                _currentRollAmount, 
                _droneMovementData.MaximumRollAmount * rollInput, 
                ref _currentRollAmountVelocity, 
                _droneMovementData.PitchRollTiltSpeed
            );
        }

        /// <summary>
        /// Handling rotations
        /// </summary>
        public void YawForce(float yawInput)
        {
            if (_droneMovementData == null) return;
            
            _targetYRotation += yawInput * _droneMovementData.MaximumYawSpeed;
            _currentYRotation = Mathf.SmoothDamp(
                _currentYRotation, 
                _targetYRotation, 
                ref _targetYRotationVelocity, 
                0.25f
            );
        }

        /// <summary>
        /// Movement forwards and backwards and tilting
        /// </summary>
        public void PitchForce(float pitchInput)
        {
            if (_rigidbody == null || _droneMovementData == null) return;
            
            _rigidbody.AddRelativeForce(Vector3.forward * pitchInput * _droneMovementData.ForwardMovementForce);
            _currentPitchAmount = Mathf.SmoothDamp(
                _currentPitchAmount, 
                _droneMovementData.MaximumPitchAmount * pitchInput, 
                ref _currentPitchAmountVelocity, 
                _droneMovementData.PitchRollTiltSpeed
            );
        }
        
        // Direct method to set input values for AI controllers
        public void SetInputs(float pitch, float roll, float yaw, float throttle)
        {
            _pitchInput = pitch;
            _rollInput = roll;
            _yawInput = yaw;
            _throttleInput = throttle;
            _isInputIdle = Mathf.Approximately(pitch, 0f) && 
                           Mathf.Approximately(roll, 0f) && 
                           Mathf.Approximately(throttle, 0f);
        }
    }
}