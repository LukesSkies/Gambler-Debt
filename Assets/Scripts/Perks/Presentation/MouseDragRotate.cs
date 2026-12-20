/// Rotates the object around the world up axis as the mouse drags sideways.
/// Set rotationSpeed to adjust drag sensitivity and invertRotation to reverse the direction.

using UnityEngine;

public class MouseDragRotate : MonoBehaviour
{
    [Header("Rotation Settings")]
    [SerializeField] private float rotationSpeed = 10f;
    [SerializeField] private bool invertRotation = false;

    // Use horizontal mouse movement to turn the model around the world up axis.
    private void OnMouseDrag()
    {
        float mouseX = Input.GetAxisRaw("Mouse X");

        if (invertRotation)
            mouseX = -mouseX;

        transform.Rotate(
            Vector3.up,
            mouseX * rotationSpeed,
            Space.World
        );
    }
}