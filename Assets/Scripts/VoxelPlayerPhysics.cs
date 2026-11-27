using System;
using UnityEngine;

public class VoxelPlayerPhysics : MonoBehaviour
{
    public Transform cameraTransform;
    public float mouseSensitivity = 2.2f;
    public float width = 0.6f;
    public float height = 1.8f;
    public float moveSpeed = 6.5f;
    public float jumpForce = 8.5f;
    public float gravity = -24f;

    public Func<Vector3Int, bool> IsBlockSolid;

    private Vector3 velocity;
    private bool isGrounded;
    private float pitch;

    void Update()
    {
        // Mouse Look
        float mouseX = Input.GetAxis("Mouse X") * mouseSensitivity;
        float mouseY = Input.GetAxis("Mouse Y") * mouseSensitivity;

        pitch = Mathf.Clamp(pitch - mouseY, -89f, 89f);
        if (cameraTransform != null)
            cameraTransform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        transform.Rotate(Vector3.up * mouseX);

        if (IsBlockSolid == null) return;

        // Movement Input
        float h = Input.GetAxisRaw("Horizontal");
        float v = Input.GetAxisRaw("Vertical");
        Vector3 wishDir = (transform.right * h + transform.forward * v).normalized;

        velocity.x = wishDir.x * moveSpeed;
        velocity.z = wishDir.z * moveSpeed;

        if (isGrounded && Input.GetButtonDown("Jump"))
        {
            velocity.y = jumpForce;
            isGrounded = false;
        }

        velocity.y += gravity * Time.deltaTime;
        MoveWithCollisions(velocity * Time.deltaTime);
    }

    void MoveWithCollisions(Vector3 delta)
    {
        Vector3 pos = transform.position;
        float halfW = width * 0.5f;

        pos.y += delta.y;
        isGrounded = false;
        if (OverlapsSolid(pos, halfW, height))
        {
            if (delta.y < 0)
            {
                pos.y = Mathf.Floor(pos.y) + 1f;
                isGrounded = true;
            }
            else if (delta.y > 0)
            {
                pos.y = Mathf.Floor(pos.y + height) - height - 0.001f;
            }
            velocity.y = 0f;
        }

        pos.x += delta.x;
        if (OverlapsSolid(pos, halfW, height))
        {
            pos.x -= delta.x;
            velocity.x = 0f;
        }

        pos.z += delta.z;
        if (OverlapsSolid(pos, halfW, height))
        {
            pos.z -= delta.z;
            velocity.z = 0f;
        }

        transform.position = pos;
    }

    bool OverlapsSolid(Vector3 footPos, float halfW, float h)
    {
        int minX = Mathf.FloorToInt(footPos.x - halfW);
        int maxX = Mathf.FloorToInt(footPos.x + halfW);
        int minY = Mathf.FloorToInt(footPos.y);
        int maxY = Mathf.FloorToInt(footPos.y + h - 0.001f);
        int minZ = Mathf.FloorToInt(footPos.z - halfW);
        int maxZ = Mathf.FloorToInt(footPos.z + halfW);

        for (int x = minX; x <= maxX; x++)
            for (int y = minY; y <= maxY; y++)
                for (int z = minZ; z <= maxZ; z++)
                    if (IsBlockSolid(new Vector3Int(x, y, z)))
                        return true;

        return false;
    }
}