/// Makes liquid sway in response to container movement and passes the motion to the shader.
/// The oscillator uses changes in position and rotation. Tune its damping to control how quickly the
/// liquid settles.

using UnityEngine;

[DisallowMultipleComponent]
public class LiquidWobble : MonoBehaviour
{
    [Header("Shader")]
    [SerializeField] private Renderer targetRenderer;

    private static readonly int RotXID = Shader.PropertyToID("_rotx");
    private static readonly int RotZID = Shader.PropertyToID("_rotz");

    private MaterialPropertyBlock propertyBlock;

    [Header("Wobble Settings")]
    [Tooltip("How quickly the liquid oscillates.")]
    [SerializeField, Min(0.1f)]
    private float frequency = 1.5f;

    [Tooltip("Approximate time for the wobble to decay back to zero.")]
    [SerializeField, Min(0.1f)]
    private float returnToZeroTime = 2f;

    [Tooltip("Maximum shader value the wobble can reach.")]
    [SerializeField, Min(0.001f)]
    private float maxWobble = 0.5f;

    [Header("Movement Sensitivity")]
    [Tooltip("How strongly movement affects the liquid.")]
    [SerializeField]
    private float movementSensitivity = 8f;

    [Header("Rotation Sensitivity")]
    [Tooltip("How strongly rotation affects the liquid.")]
    [SerializeField]
    private float rotationSensitivity = 0.5f;

    [Header("Axis Direction")]
    [SerializeField] private float xDirection = 1f;
    [SerializeField] private float zDirection = 1f;

    private float wobbleX;
    private float wobbleZ;

    private float velocityX;
    private float velocityZ;

    private Vector3 lastPosition;
    private Quaternion lastRotation;

    private Vector3 lastWorldVelocity;
    private Vector3 lastLocalAngularVelocity;

    private bool initialized;

    private void Awake()
    {
        if (targetRenderer == null)
            targetRenderer = GetComponent<Renderer>();

        propertyBlock = new MaterialPropertyBlock();
    }

    // Start from the current transform so enabling the object does not create a sudden splash.
    private void OnEnable()
    {
        initialized = false;

        wobbleX = 0f;
        wobbleZ = 0f;

        velocityX = 0f;
        velocityZ = 0f;

        ApplyShaderValues();
    }

    // Measure the container's movement after its position has updated.
    private void LateUpdate()
    {
        if (targetRenderer == null)
            return;

        float dt = Time.deltaTime;

        if (dt <= 0f)
            return;

        Vector3 currentPosition = transform.position;
        Quaternion currentRotation = transform.rotation;

        if (!initialized)
        {
            lastPosition = currentPosition;
            lastRotation = currentRotation;

            lastWorldVelocity = Vector3.zero;
            lastLocalAngularVelocity = Vector3.zero;

            initialized = true;
            return;
        }

        Vector3 worldVelocity =
            (currentPosition - lastPosition) / dt;

        Vector3 worldAcceleration =
            (worldVelocity - lastWorldVelocity) / dt;

        Vector3 localAcceleration =
            transform.InverseTransformDirection(worldAcceleration);

        Quaternion rotationDelta =
            Quaternion.Inverse(lastRotation) * currentRotation;

        rotationDelta.ToAngleAxis(out float angle, out Vector3 axis);

        if (angle > 180f)
            angle -= 360f;

        Vector3 localAngularVelocity =
            axis * (angle * Mathf.Deg2Rad / dt);

        Vector3 localAngularAcceleration =
            (localAngularVelocity - lastLocalAngularVelocity) / dt;

        float forceX =
            -localAcceleration.z * movementSensitivity
            - localAngularAcceleration.x * rotationSensitivity;

        float forceZ =
            localAcceleration.x * movementSensitivity
            - localAngularAcceleration.z * rotationSensitivity;

        forceX *= xDirection;
        forceZ *= zDirection;

        UpdateOscillator(ref wobbleX, ref velocityX, forceX, dt);
        UpdateOscillator(ref wobbleZ, ref velocityZ, forceZ, dt);

        lastPosition = currentPosition;
        lastRotation = currentRotation;

        lastWorldVelocity = worldVelocity;
        lastLocalAngularVelocity = localAngularVelocity;

        ApplyShaderValues();
    }

    // Let the liquid swing back towards rest and lose energy over time.
    private void UpdateOscillator(
        ref float value,
        ref float velocity,
        float force,
        float dt)
    {
        float angularFrequency = 2f * Mathf.PI * frequency;

        float springForce =
            angularFrequency * angularFrequency;

        float dampingRate = 3f / returnToZeroTime;

        velocity += force * dt;

        velocity -= springForce * value * dt;

        velocity *= Mathf.Exp(-dampingRate * dt);

        value += velocity * dt;

        value = Mathf.Clamp(value, -maxWobble, maxWobble);

        if (Mathf.Abs(value) < 0.0001f &&
            Mathf.Abs(velocity) < 0.0001f)
        {
            value = 0f;
            velocity = 0f;
        }
    }

    // SHADER UPDATES
    // Send the current wobble offsets to the renderer for this frame.
    private void ApplyShaderValues()
    {
        if (targetRenderer == null)
            return;

        targetRenderer.GetPropertyBlock(propertyBlock);

        propertyBlock.SetFloat(RotXID, wobbleX);
        propertyBlock.SetFloat(RotZID, wobbleZ);

        targetRenderer.SetPropertyBlock(propertyBlock);
    }

    // Clear the visible wobble when the component stops running.
    private void OnDisable()
    {
        wobbleX = 0f;
        wobbleZ = 0f;

        velocityX = 0f;
        velocityZ = 0f;

        ApplyShaderValues();
    }
}
