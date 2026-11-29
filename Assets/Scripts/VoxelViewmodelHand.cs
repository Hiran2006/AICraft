using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class VoxelViewmodelHand : MonoBehaviour
{
    public bool Hidden { get; set; }

    private VoxelPlayerPhysics playerPhysics;
    private VoxelHotbarUI hotbarUI;
    private VoxelInventoryUI inventoryUI;
    private Material opaqueBlockMat;
    private Material transparentBlockMat;
    private Material itemSpriteMat;

    private GameObject holder;
    private MeshFilter meshFilter;
    private MeshRenderer meshRenderer;

    private readonly Dictionary<byte, Mesh> cachedMeshes = new Dictionary<byte, Mesh>();
    private byte currentDisplayedID = 255;
    private float bobTime;
    private float swingTimer;
    private float swingDuration = 0.24f;

    public void Initialize(Transform cameraTransform, VoxelPlayerPhysics physics, VoxelHotbarUI hotbar, VoxelInventoryUI inventory, Material opaqueMat, Material transparentMat)
    {
        playerPhysics = physics;
        hotbarUI = hotbar;
        inventoryUI = inventory;
        opaqueBlockMat = opaqueMat;
        transparentBlockMat = transparentMat;

        Shader spriteShader = Shader.Find("Sprites/Default");
        if (spriteShader != null)
            itemSpriteMat = new Material(spriteShader);

        holder = new GameObject("HeldViewmodel");
        holder.transform.SetParent(cameraTransform, false);

        meshFilter = holder.AddComponent<MeshFilter>();
        meshRenderer = holder.AddComponent<MeshRenderer>();
        meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;

        RefreshVisual(0, true);
    }

    public void TriggerSwing(float duration = 0.24f)
    {
        swingDuration = Mathf.Max(0.12f, duration);
        if (swingTimer <= 0f)
            swingTimer = swingDuration;
    }

    void LateUpdate()
    {
        if (holder == null) return;

        if (Hidden)
        {
            meshRenderer.enabled = false;
            return;
        }

        meshRenderer.enabled = true;
        byte heldID = hotbarUI != null ? hotbarUI.SelectedBlockID : (byte)0;
        if (heldID != currentDisplayedID)
            RefreshVisual(heldID, false);

        float dt = Time.deltaTime;
        float speed = playerPhysics != null ? playerPhysics.HorizontalSpeed : 0f;
        bool grounded = playerPhysics != null && playerPhysics.IsGrounded;
        if (speed > 0.2f && (grounded || (playerPhysics != null && playerPhysics.IsInWater)))
            bobTime += dt * (playerPhysics.IsSprinting ? 12.5f : 8.8f);
        else
            bobTime = Mathf.Lerp(bobTime, Mathf.Round(bobTime / Mathf.PI) * Mathf.PI, dt * 6f);

        float bobX = Mathf.Cos(bobTime * 0.5f) * 0.022f * Mathf.Clamp01(speed / 6.5f);
        float bobY = Mathf.Abs(Mathf.Sin(bobTime)) * -0.025f * Mathf.Clamp01(speed / 6.5f);

        float swingOffsetPos = 0f;
        float swingPitch = 0f;
        float swingYaw = 0f;
        if (swingTimer > 0f)
        {
            swingTimer = Mathf.Max(0f, swingTimer - dt);
            float p = 1f - (swingTimer / swingDuration);
            float arc = Mathf.Sin(p * Mathf.PI);
            swingOffsetPos = arc * 0.14f;
            swingPitch = -arc * 48f;
            swingYaw = arc * 22f;
        }

        bool isBlock = VoxelBlocks.IsPlaceableBlock(heldID);
        bool isEmpty = heldID == 0;

        Vector3 basePos = isEmpty
            ? new Vector3(0.42f, -0.36f, 0.56f)
            : (isBlock ? new Vector3(0.42f, -0.34f, 0.62f) : new Vector3(0.40f, -0.30f, 0.58f));

        Vector3 baseRot = isEmpty
            ? new Vector3(14f, -24f, 8f)
            : (isBlock ? new Vector3(8f, -35f, 4f) : new Vector3(12f, -18f, -14f));

        holder.transform.localPosition = basePos + new Vector3(bobX - swingOffsetPos * 0.45f, bobY - swingOffsetPos * 0.25f, swingOffsetPos * 0.7f);
        holder.transform.localRotation = Quaternion.Euler(baseRot + new Vector3(swingPitch, swingYaw, 0f));
    }

    void RefreshVisual(byte id, bool force)
    {
        if (!force && id == currentDisplayedID) return;
        currentDisplayedID = id;

        if (id == 0)
        {
            meshFilter.sharedMesh = GetOrCreateArmMesh();
            meshRenderer.sharedMaterial = itemSpriteMat;
            if (itemSpriteMat != null) itemSpriteMat.mainTexture = Texture2D.whiteTexture;
            holder.transform.localScale = new Vector3(0.18f, 0.18f, 0.48f);
            return;
        }

        if (VoxelBlocks.IsPlaceableBlock(id))
        {
            meshFilter.sharedMesh = GetOrCreateBlockMesh(id);
            meshRenderer.sharedMaterial = VoxelBlocks.IsTransparent(id) && transparentBlockMat != null
                ? transparentBlockMat
                : opaqueBlockMat;
            holder.transform.localScale = Vector3.one * 0.28f;
            return;
        }

        Texture2D icon = inventoryUI != null ? inventoryUI.GetBlockIcon(id) : null;
        meshFilter.sharedMesh = GetOrCreateItemQuadMesh();
        meshRenderer.sharedMaterial = itemSpriteMat;
        if (itemSpriteMat != null)
            itemSpriteMat.mainTexture = icon != null ? icon : Texture2D.whiteTexture;
        holder.transform.localScale = Vector3.one * 0.34f;
    }

    Mesh GetOrCreateArmMesh()
    {
        if (cachedMeshes.TryGetValue(0, out Mesh existing))
            return existing;

        Mesh m = BuildBoxMesh(0, false, new Color(0.86f, 0.68f, 0.54f, 1f));
        cachedMeshes[0] = m;
        return m;
    }

    Mesh GetOrCreateBlockMesh(byte id)
    {
        if (cachedMeshes.TryGetValue(id, out Mesh existing))
            return existing;

        int slice = VoxelBlocks.GetParticleTextureSlice(id);
        Mesh m = BuildBoxMesh(slice, true, Color.white);
        cachedMeshes[id] = m;
        return m;
    }

    Mesh GetOrCreateItemQuadMesh()
    {
        const byte quadKey = 250;
        if (cachedMeshes.TryGetValue(quadKey, out Mesh existing))
            return existing;

        Mesh m = new Mesh();
        m.vertices = new[]
        {
            new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f),
            new Vector3(0.5f, -0.5f, 0f), new Vector3(-0.5f, -0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f)
        };
        m.uv = new[]
        {
            new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1),
            new Vector2(1, 0), new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1)
        };
        m.colors = new[]
        {
            Color.white, Color.white, Color.white, Color.white,
            new Color(0.85f, 0.85f, 0.85f, 1f), new Color(0.85f, 0.85f, 0.85f, 1f),
            new Color(0.85f, 0.85f, 0.85f, 1f), new Color(0.85f, 0.85f, 0.85f, 1f)
        };
        m.triangles = new[] { 0, 2, 1, 0, 3, 2, 4, 6, 5, 4, 7, 6 };
        m.RecalculateBounds();
        cachedMeshes[quadKey] = m;
        return m;
    }

    static Mesh BuildBoxMesh(int slice, bool voxelShaderFormat, Color tint)
    {
        Mesh mesh = new Mesh();
        Vector3[] verts =
        {
            new Vector3(-0.5f,-0.5f, 0.5f), new Vector3( 0.5f,-0.5f, 0.5f), new Vector3( 0.5f, 0.5f, 0.5f), new Vector3(-0.5f, 0.5f, 0.5f),
            new Vector3( 0.5f,-0.5f,-0.5f), new Vector3(-0.5f,-0.5f,-0.5f), new Vector3(-0.5f, 0.5f,-0.5f), new Vector3( 0.5f, 0.5f,-0.5f),
            new Vector3( 0.5f,-0.5f, 0.5f), new Vector3( 0.5f,-0.5f,-0.5f), new Vector3( 0.5f, 0.5f,-0.5f), new Vector3( 0.5f, 0.5f, 0.5f),
            new Vector3(-0.5f,-0.5f,-0.5f), new Vector3(-0.5f,-0.5f, 0.5f), new Vector3(-0.5f, 0.5f, 0.5f), new Vector3(-0.5f, 0.5f,-0.5f),
            new Vector3(-0.5f, 0.5f, 0.5f), new Vector3( 0.5f, 0.5f, 0.5f), new Vector3( 0.5f, 0.5f,-0.5f), new Vector3(-0.5f, 0.5f,-0.5f),
            new Vector3(-0.5f,-0.5f,-0.5f), new Vector3( 0.5f,-0.5f,-0.5f), new Vector3( 0.5f,-0.5f, 0.5f), new Vector3(-0.5f,-0.5f, 0.5f)
        };
        Vector3[] norms =
        {
            Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward,
            Vector3.back, Vector3.back, Vector3.back, Vector3.back,
            Vector3.right, Vector3.right, Vector3.right, Vector3.right,
            Vector3.left, Vector3.left, Vector3.left, Vector3.left,
            Vector3.up, Vector3.up, Vector3.up, Vector3.up,
            Vector3.down, Vector3.down, Vector3.down, Vector3.down
        };
        var uvs = new Vector2[24];
        for (int f = 0; f < 6; f++)
        {
            int b = f * 4;
            uvs[b + 0] = new Vector2(0, 0);
            uvs[b + 1] = new Vector2(1, 0);
            uvs[b + 2] = new Vector2(1, 1);
            uvs[b + 3] = new Vector2(0, 1);
        }

        int[] tris = new int[36];
        for (int f = 0; f < 6; f++)
        {
            int v = f * 4;
            int t = f * 6;
            tris[t + 0] = v + 0; tris[t + 1] = v + 2; tris[t + 2] = v + 1;
            tris[t + 3] = v + 0; tris[t + 4] = v + 3; tris[t + 5] = v + 2;
        }

        mesh.vertices = verts;
        mesh.normals = norms;
        mesh.uv = uvs;

        if (voxelShaderFormat)
        {
            var uv1 = new List<Vector2>(24);
            var uv2 = new List<Vector3>(24);
            for (int i = 0; i < 24; i++)
            {
                uv1.Add(new Vector2(slice, 0f));
                uv2.Add(new Vector3(1f, 0f, 1f));
            }
            mesh.SetUVs(1, uv1);
            mesh.SetUVs(2, uv2);
        }
        else
        {
            var cols = new Color[24];
            float[] shade = { 0.92f, 0.85f, 0.88f, 0.88f, 1f, 0.78f };
            for (int f = 0; f < 6; f++)
                for (int k = 0; k < 4; k++)
                    cols[f * 4 + k] = tint * shade[f];
            mesh.colors = cols;
        }

        mesh.triangles = tris;
        mesh.RecalculateBounds();
        return mesh;
    }

    void OnDestroy()
    {
        foreach (var m in cachedMeshes.Values)
            if (m != null) Destroy(m);
        cachedMeshes.Clear();
        if (itemSpriteMat != null) Destroy(itemSpriteMat);
        if (holder != null) Destroy(holder);
    }
}
