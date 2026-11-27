using System;
using UnityEngine;

public static class VoxelRaycast
{
    public struct HitInfo
    {
        public bool hit;
        public Vector3Int blockPos;
        public Vector3Int faceNormal;
    }

    public static HitInfo Raycast(Vector3 origin, Vector3 direction, float maxDistance, Func<Vector3Int, bool> isSolid)
    {
        direction.Normalize();

        int x = Mathf.FloorToInt(origin.x);
        int y = Mathf.FloorToInt(origin.y);
        int z = Mathf.FloorToInt(origin.z);

        int stepX = direction.x > 0 ? 1 : -1;
        int stepY = direction.y > 0 ? 1 : -1;
        int stepZ = direction.z > 0 ? 1 : -1;

        float tDeltaX = direction.x != 0 ? Mathf.Abs(1f / direction.x) : float.MaxValue;
        float tDeltaY = direction.y != 0 ? Mathf.Abs(1f / direction.y) : float.MaxValue;
        float tDeltaZ = direction.z != 0 ? Mathf.Abs(1f / direction.z) : float.MaxValue;

        float tMaxX = direction.x > 0 ? (x + 1 - origin.x) * tDeltaX : (origin.x - x) * tDeltaX;
        float tMaxY = direction.y > 0 ? (y + 1 - origin.y) * tDeltaY : (origin.y - y) * tDeltaY;
        float tMaxZ = direction.z > 0 ? (z + 1 - origin.z) * tDeltaZ : (origin.z - z) * tDeltaZ;

        Vector3Int normal = Vector3Int.zero;
        float distance = 0f;

        while (distance <= maxDistance)
        {
            Vector3Int current = new Vector3Int(x, y, z);
            if (isSolid(current))
                return new HitInfo { hit = true, blockPos = current, faceNormal = normal };

            if (tMaxX < tMaxY)
            {
                if (tMaxX < tMaxZ)
                {
                    distance = tMaxX; tMaxX += tDeltaX; x += stepX;
                    normal = new Vector3Int(-stepX, 0, 0);
                }
                else
                {
                    distance = tMaxZ; tMaxZ += tDeltaZ; z += stepZ;
                    normal = new Vector3Int(0, 0, -stepZ);
                }
            }
            else
            {
                if (tMaxY < tMaxZ)
                {
                    distance = tMaxY; tMaxY += tDeltaY; y += stepY;
                    normal = new Vector3Int(0, -stepY, 0);
                }
                else
                {
                    distance = tMaxZ; tMaxZ += tDeltaZ; z += stepZ;
                    normal = new Vector3Int(0, 0, -stepZ);
                }
            }
        }

        return new HitInfo { hit = false };
    }
}