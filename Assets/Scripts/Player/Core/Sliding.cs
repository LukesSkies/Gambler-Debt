/// Starts a slide from forward input and applies movement until the slide ends.
/// This standalone controller reads its own slide key. PlayerMove also contains a separate slide
/// implementation.

using UnityEngine;
using UnityEngine.Rendering;

public class Sliding : MonoBehaviour
{
    private Rigidbody _rb;
    private PlayerMove _pm;

    [Header("Sliding")]
    [SerializeField] private float _maxSlideTime;
    [SerializeField] private float _slideForce;
    [SerializeField] private float _slideYScale;
    private float _startYScale;
    private float _slideTimer;

    [Header("Keybinds")]
    [SerializeField] private KeyCode _slideKey = KeyCode.C;
    private float _horizontalInput;
    private float _verticalInput;

    private bool _sliding;

    void Start()
    {
        _rb = GetComponent<Rigidbody>();
        _pm = GetComponent<PlayerMove>();

        _startYScale = transform.localScale.y;
    }

    // Require forward input when the slide key is pressed.
    void Update()
    {
        _horizontalInput = Input.GetAxisRaw("Horizontal");
        _verticalInput = Input.GetAxisRaw("Vertical");

        if (Input.GetKeyDown(_slideKey) && _verticalInput > 0)
        {
            StartSlide();
        }
    }

    private void FixedUpdate()
    {
        if (_sliding)
        {
            SlidingMovement();
        }
    }

    // Lower the player, push the body towards the ground and reset the slide timer.
    private void StartSlide()
    {
        _sliding = true;
        transform.localScale = new Vector3(transform.localScale.x, _slideYScale, transform.localScale.z);
        _rb.AddForce(Vector3.down * 5f, ForceMode.Impulse);
        _slideTimer = _maxSlideTime;
    }

    // Use the slope and vertical speed to decide when the slide timer runs down.
    private void SlidingMovement()
    {
        Vector3 inputDir = transform.forward * _verticalInput + transform.right * _horizontalInput;

        if (!_pm.OnSlope() || _rb.linearVelocity.y > -0.1f)
        {
            _rb.AddForce(inputDir.normalized * _slideForce * 10f, ForceMode.Force);

            _slideTimer -= Time.deltaTime;
        }
        else
        {
            _rb.AddForce(_pm.GetSlopeMoveDir(inputDir) * _slideForce * 10f, ForceMode.Force);
        }

        if (_slideTimer <= 0)
        {
            StopSlide();
        }
    }

    // Restore the original height and stop applying slide movement.
    private void StopSlide()
    {
        _sliding = false;
        transform.localScale = new Vector3(transform.localScale.x, _startYScale, transform.localScale.z);
        _rb.AddForce(Vector3.up * 5f, ForceMode.Impulse);
    }
}
