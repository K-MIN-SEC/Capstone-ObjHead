using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

[DisallowMultipleComponent]
[RequireComponent(typeof(SpriteRenderer))]
public partial class TerrainManager : MonoBehaviour
{
    [Header("Source")]
    [FormerlySerializedAs("sourceTexture")]
    [SerializeField] private Texture2D visualSourceTexture;
    [SerializeField] private Texture2D collisionMaskTexture;
    [SerializeField] private SpriteRenderer terrainRenderer;
    [SerializeField] private Transform chunkRoot;

    [Header("Coordinates")]
    [SerializeField] private Vector2 terrainOriginWorld = Vector2.zero;
    [SerializeField] private int pixelsPerUnit = 32;
    [SerializeField, Range(1f, 2.5f)] private float horizontalExpansion = 1f;
    [SerializeField, Range(0f, 24f)] private float upperSkyPaddingWorld = 16f;

    [Header("Collision")]
    [SerializeField] private int chunkSizePx = 64;
    [SerializeField] private int collisionCellSizePx = 4;
    [SerializeField, Range(0f, 1f)] private float collisionSolidRatioThreshold = 0.4f;
    [FormerlySerializedAs("alphaThreshold")]
    [SerializeField, Range(0f, 1f)] private float maskAlphaThreshold = 0.1f;
    [SerializeField] private bool mergeVisibleTerrainIntoCollision = true;
    [SerializeField] private bool buildCollidersOnStart = true;
    [SerializeField, Min(0f)] private float characterBuildClearanceWorld = 0.08f;

    [Header("Terrain Rules")]
    [SerializeField] private bool useIndestructibleTerrain;
    [SerializeField] private Color baseTerrainColor = new Color32(126, 82, 45, 255);
    [SerializeField] private Color createdTerrainColor = new Color32(105, 190, 84, 255);
    [SerializeField] private Color indestructibleTerrainColor = new Color32(118, 122, 128, 255);

    [Header("Debug")]
    [SerializeField] private bool drawChunkGizmos = true;

    private Texture2D runtimeVisualTexture;
    private Texture2D runtimeCollisionTexture;
    private Sprite runtimeSprite;
    private bool[,] solidMask;
    private TerrainType[,] terrainTypeMask;
    private TerrainChunk[,] chunks;
    private readonly HashSet<TerrainChunk> dirtyChunks = new HashSet<TerrainChunk>();
    private bool initialized;
    private int surfaceMinX=int.MaxValue,surfaceMinY=int.MaxValue,surfaceMaxX=-1,surfaceMaxY=-1;

    public event Action TerrainChanged;
    public event Action<TerrainEditOperation> OperationApplied;

    public int WidthPx => runtimeVisualTexture != null
        ? runtimeVisualTexture.width
        : visualSourceTexture != null ? visualSourceTexture.width : 0;
    public int HeightPx => runtimeVisualTexture != null
        ? runtimeVisualTexture.height
        : visualSourceTexture != null ? visualSourceTexture.height : 0;
    public int PixelsPerUnit => Mathf.Max(1, pixelsPerUnit);
    public float HorizontalExpansion => Mathf.Max(1f, horizontalExpansion);
    public float UpperSkyPaddingWorld => Mathf.Max(0f, upperSkyPaddingWorld);
    public int UpperSkyPaddingPx => Mathf.Max(0, Mathf.RoundToInt(UpperSkyPaddingWorld * PixelsPerUnit));
    public Vector2 TerrainOriginWorld => terrainOriginWorld;
    public bool IsInitialized => initialized;
    public Texture2D RuntimeVisualTexture => runtimeVisualTexture;
    public Texture2D RuntimeCollisionTexture => runtimeCollisionTexture;

    public Bounds GetTerrainBounds()
    {
        float width = WidthPx / (float)PixelsPerUnit;
        float height = HeightPx / (float)PixelsPerUnit;
        Vector3 center = new Vector3(
            terrainOriginWorld.x + width * 0.5f,
            terrainOriginWorld.y + height * 0.5f,
            0f);
        return new Bounds(center, new Vector3(width, height, 0f));
    }

    public bool TryGetLowestSolidWorldY(out float lowestWorldY)
    {
        lowestWorldY = terrainOriginWorld.y;
        if (!EnsureInitialized())
        {
            return false;
        }

        for (int y = 0; y < HeightPx; y++)
        {
            for (int x = 0; x < WidthPx; x++)
            {
                if (!solidMask[x, y])
                {
                    continue;
                }

                lowestWorldY = terrainOriginWorld.y + y / (float)PixelsPerUnit;
                return true;
            }
        }

        return false;
    }

    public void SetTerrainOriginWorld(Vector2 originWorld)
    {
        terrainOriginWorld = originWorld;

        if (terrainRenderer != null)
        {
            Vector3 rendererPosition = terrainRenderer.transform.position;
            terrainRenderer.transform.position =
                new Vector3(originWorld.x, originWorld.y, rendererPosition.z);
        }

        if (chunkRoot != null)
        {
            if (terrainRenderer != null && chunkRoot.IsChildOf(terrainRenderer.transform))
            {
                Vector3 localPosition = chunkRoot.localPosition;
                chunkRoot.localPosition = new Vector3(0f, 0f, localPosition.z);
            }
            else
            {
                Vector3 chunkPosition = chunkRoot.position;
                chunkRoot.position = new Vector3(originWorld.x, originWorld.y, chunkPosition.z);
            }
        }
    }

    private void Reset()
    {
        terrainRenderer = GetComponent<SpriteRenderer>();
    }

    private void Start()
    {
        if (!initialized && visualSourceTexture != null)
        {
            InitializeTerrain();
        }
    }

    public void Configure(
        Texture2D terrainTexture,
        SpriteRenderer renderer,
        Transform terrainChunkRoot,
        Vector2 originWorld,
        int ppu,
        int chunkSize,
        int collisionCellSize)
    {
        Configure(terrainTexture, null, renderer, terrainChunkRoot, originWorld, ppu, chunkSize, collisionCellSize);
    }

    public void Configure(
        Texture2D terrainVisualTexture,
        Texture2D terrainCollisionMask,
        SpriteRenderer renderer,
        Transform terrainChunkRoot,
        Vector2 originWorld,
        int ppu,
        int chunkSize,
        int collisionCellSize)
    {
        Configure(
            terrainVisualTexture,
            terrainCollisionMask,
            renderer,
            terrainChunkRoot,
            originWorld,
            ppu,
            chunkSize,
            collisionCellSize,
            1f);
    }

    public void Configure(
        Texture2D terrainVisualTexture,
        Texture2D terrainCollisionMask,
        SpriteRenderer renderer,
        Transform terrainChunkRoot,
        Vector2 originWorld,
        int ppu,
        int chunkSize,
        int collisionCellSize,
        float horizontalScale)
    {
        Configure(
            terrainVisualTexture,
            terrainCollisionMask,
            renderer,
            terrainChunkRoot,
            originWorld,
            ppu,
            chunkSize,
            collisionCellSize,
            horizontalScale,
            upperSkyPaddingWorld);
    }

    public void Configure(
        Texture2D terrainVisualTexture,
        Texture2D terrainCollisionMask,
        SpriteRenderer renderer,
        Transform terrainChunkRoot,
        Vector2 originWorld,
        int ppu,
        int chunkSize,
        int collisionCellSize,
        float horizontalScale,
        float upperPaddingWorld)
    {
        visualSourceTexture = terrainVisualTexture;
        collisionMaskTexture = terrainCollisionMask;
        terrainRenderer = renderer;
        chunkRoot = terrainChunkRoot;
        terrainOriginWorld = originWorld;
        pixelsPerUnit = Mathf.Max(1, ppu);
        chunkSizePx = Mathf.Max(1, chunkSize);
        collisionCellSizePx = NormalizeCollisionCellSize(collisionCellSize);
        horizontalExpansion = Mathf.Clamp(horizontalScale, 1f, 2.5f);
        upperSkyPaddingWorld = Mathf.Max(0f, upperPaddingWorld);
        InitializeTerrain();
    }

    public void InitializeTerrain()
    {
        if (visualSourceTexture == null)
        {
            Debug.LogError("TerrainManager needs a visual source texture.");
            return;
        }

        Texture2D maskSource = collisionMaskTexture;
        if (maskSource != null &&
            (maskSource.width != visualSourceTexture.width || maskSource.height != visualSourceTexture.height))
        {
            Debug.LogWarning("Collision mask resolution differs from the visual texture. Falling back to visual alpha.");
            maskSource = null;
        }

        if (terrainRenderer == null)
        {
            terrainRenderer = GetComponent<SpriteRenderer>();
        }

        int topPaddingPx = UpperSkyPaddingPx;
        runtimeVisualTexture = CreateExpandedRuntimeTexture(
            visualSourceTexture,
            HorizontalExpansion,
            topPaddingPx);
        runtimeVisualTexture.name = visualSourceTexture.name + "_RuntimeVisual";
        runtimeVisualTexture.filterMode = FilterMode.Point;
        runtimeVisualTexture.wrapMode = TextureWrapMode.Clamp;

        runtimeCollisionTexture = CreateExpandedRuntimeTexture(
            maskSource != null ? maskSource : visualSourceTexture,
            HorizontalExpansion,
            topPaddingPx);
        runtimeCollisionTexture.name = (maskSource != null ? maskSource.name : visualSourceTexture.name) + "_RuntimeCollision";
        runtimeCollisionTexture.filterMode = FilterMode.Point;
        runtimeCollisionTexture.wrapMode = TextureWrapMode.Clamp;

        BuildMasks();
        ApplyRuntimeSprite();
        BuildChunks();
        initialized = true;
        ResetNetworkTileCache();

        if (buildCollidersOnStart)
        {
            RebuildAllColliders();
        }
    }

    public void ResetTerrain()
    {
        InitializeTerrain();
    }

    public Vector2Int WorldToPixel(Vector2 worldPosition)
    {
        Vector2 local = worldPosition - terrainOriginWorld;
        return new Vector2Int(
            Mathf.FloorToInt(local.x * PixelsPerUnit),
            Mathf.FloorToInt(local.y * PixelsPerUnit));
    }

    public Vector2 PixelToWorld(Vector2Int pixel)
    {
        return terrainOriginWorld + new Vector2(
            (pixel.x + 0.5f) / PixelsPerUnit,
            (pixel.y + 0.5f) / PixelsPerUnit);
    }

    public bool IsPixelInBounds(Vector2Int pixel)
    {
        return pixel.x >= 0 && pixel.y >= 0 && pixel.x < WidthPx && pixel.y < HeightPx;
    }

    public bool IsSolidWorld(Vector2 worldPosition)
    {
        if (!EnsureInitialized())
        {
            return false;
        }

        Vector2Int pixel = WorldToPixel(worldPosition);
        return IsPixelInBounds(pixel) && solidMask[pixel.x, pixel.y];
    }

    public bool FindTerrainSurface(float worldX, out Vector2 surfaceWorld)
    {
        surfaceWorld = Vector2.zero;
        if (!EnsureInitialized())
        {
            return false;
        }

        Vector2Int pixel = WorldToPixel(new Vector2(worldX, terrainOriginWorld.y));
        if (pixel.x < 0 || pixel.x >= WidthPx)
        {
            return false;
        }

        for (int y = HeightPx - 2; y >= 0; y--)
        {
            Vector2 solidPoint = PixelToWorld(new Vector2Int(pixel.x, y));
            Vector2 abovePoint = PixelToWorld(new Vector2Int(pixel.x, y + 1));
            if (IsSolidWorld(solidPoint) && !IsSolidWorld(abovePoint))
            {
                surfaceWorld = abovePoint;
                return true;
            }
        }

        return false;
    }

    public bool FindValidCharacterSpawn(
        TerrainCharacterSpawnRequest request,
        System.Random random,
        out Vector2 spawnWorld)
    {
        return FindValidCharacterSpawn(request, random, out spawnWorld, out _);
    }

    public bool FindValidCharacterSpawn(
        TerrainCharacterSpawnRequest request,
        System.Random random,
        out Vector2 spawnWorld,
        out bool usedFallback)
    {
        spawnWorld = Vector2.zero;
        usedFallback = false;
        if (!EnsureInitialized() || random == null)
        {
            return false;
        }

        float minX = Mathf.Min(request.minWorldX, request.maxWorldX);
        float maxX = Mathf.Max(request.minWorldX, request.maxWorldX);
        int attempts = Mathf.Max(1, request.randomAttempts);
        for (int attempt = 0; attempt < attempts; attempt++)
        {
            float x = Mathf.Lerp(minX, maxX, (float)random.NextDouble());
            if (TryBuildCharacterSpawnAtX(request, x, out spawnWorld))
            {
                return true;
            }
        }

        const int scanSteps = 60;
        List<int> shuffledSteps = new List<int>(scanSteps + 1);
        for (int step = 0; step <= scanSteps; step++)
        {
            shuffledSteps.Add(step);
        }

        for (int i = shuffledSteps.Count - 1; i > 0; i--)
        {
            int swapIndex = random.Next(i + 1);
            int value = shuffledSteps[i];
            shuffledSteps[i] = shuffledSteps[swapIndex];
            shuffledSteps[swapIndex] = value;
        }

        for (int index = 0; index < shuffledSteps.Count; index++)
        {
            int step = shuffledSteps[index];
            float x = Mathf.Lerp(minX, maxX, step / (float)scanSteps);
            if (TryBuildCharacterSpawnAtX(request, x, out spawnWorld))
            {
                usedFallback = true;
                return true;
            }
        }

        return false;
    }

    public bool FindValidItemSpawn(
        TerrainItemSpawnRequest request,
        System.Random random,
        out Vector2 spawnWorld)
    {
        spawnWorld = Vector2.zero;
        if (!EnsureInitialized() || random == null)
        {
            return false;
        }

        float minX = Mathf.Min(request.minWorldX, request.maxWorldX);
        float maxX = Mathf.Max(request.minWorldX, request.maxWorldX);
        int attempts = Mathf.Max(1, request.randomAttempts);
        for (int attempt = 0; attempt < attempts; attempt++)
        {
            float x = Mathf.Lerp(minX, maxX, (float)random.NextDouble());
            if (!FindTerrainSurface(x, out Vector2 surface))
            {
                continue;
            }

            float height = Mathf.Lerp(
                Mathf.Max(0.05f, request.minimumHeightAboveSurface),
                Mathf.Max(request.minimumHeightAboveSurface, request.maximumHeightAboveSurface),
                (float)random.NextDouble());
            Vector2 candidate = new Vector2(x, surface.y + height);
            if (IsValidItemSpawnCandidate(request, candidate, surface.y))
            {
                spawnWorld = candidate;
                return true;
            }
        }

        return false;
    }

    public TerrainType GetTerrainTypeWorld(Vector2 worldPosition)
    {
        if (!EnsureInitialized())
        {
            return TerrainType.Empty;
        }

        Vector2Int pixel = WorldToPixel(worldPosition);
        return IsPixelInBounds(pixel) ? terrainTypeMask[pixel.x, pixel.y] : TerrainType.Empty;
    }

    public TerrainHit CheckTerrainHit(Vector2 previousWorld, Vector2 currentWorld)
    {
        if (!EnsureInitialized())
        {
            return TerrainHit.Miss;
        }

        float distance = Vector2.Distance(previousWorld, currentWorld);
        int steps = Mathf.Max(1, Mathf.CeilToInt(distance * PixelsPerUnit * 2f));
        for (int i = 0; i <= steps; i++)
        {
            Vector2 sample = Vector2.Lerp(previousWorld, currentWorld, i / (float)steps);
            Vector2Int pixel = WorldToPixel(sample);
            if (IsPixelInBounds(pixel) && solidMask[pixel.x, pixel.y])
            {
                return new TerrainHit(true, sample, pixel, terrainTypeMask[pixel.x, pixel.y]);
            }
        }

        return TerrainHit.Miss;
    }

    public bool TryCheckTerrainHit(Vector2 previousWorld, Vector2 currentWorld, out TerrainHit hit)
    {
        hit = CheckTerrainHit(previousWorld, currentWorld);
        return hit.hit;
    }

    public bool DestroyCircle(Vector2 worldCenter, int radiusPx)
    {
        if(!ObjectHeadCommonAuthority.CanEditTerrain)return false;
        if (!EnsureInitialized() || radiusPx <= 0)
        {
            return false;
        }

        bool changed = DestroyCircleInternal(worldCenter, radiusPx);
        ApplyTextureAndDirtyChunks(changed);
        PublishOperation(
            changed,
            TerrainEditOperation.Circle(
                TerrainEditOperationKind.DestroyCircle,
                WorldToPixel(worldCenter),
                radiusPx,
                TerrainType.Empty));
        return changed;
    }

    // One authoritative edit and one texture/collider upload for a full-width laser.
    public bool DestroyHorizontalBand(float worldY, int halfHeightPx)
    {
        if (!ObjectHeadCommonAuthority.CanEditTerrain || !EnsureInitialized() || halfHeightPx <= 0) return false;
        var center = WorldToPixel(new Vector2(GetTerrainBounds().center.x, worldY));
        var operation = TerrainEditOperation.Ellipse(TerrainEditOperationKind.DestroyHorizontalBand,
            center, runtimeVisualTexture.width, halfHeightPx, TerrainType.Empty);
        bool changed = DestroyHorizontalBandInternal(center.y, halfHeightPx);
        ApplyTextureAndDirtyChunks(changed);
        PublishOperation(changed, operation);
        return changed;
    }

    private bool DestroyHorizontalBandInternal(int centerY, int radius)
    {
        bool changed = false;
        for (int y = Mathf.Max(0, centerY-radius); y <= Mathf.Min(runtimeVisualTexture.height-1, centerY+radius); y++)
        for (int x = 0; x < runtimeVisualTexture.width; x++)
        {
            var type = terrainTypeMask[x,y];
            if (type != TerrainType.Base && type != TerrainType.Created && type != TerrainType.Cloud && type != TerrainType.Ice) continue;
            solidMask[x,y] = false; terrainTypeMask[x,y] = TerrainType.Empty;
            runtimeVisualTexture.SetPixel(x,y,Color.clear); runtimeCollisionTexture.SetPixel(x,y,Color.clear);
            MarkDirtyPixelAndNeighbors(x,y); changed = true;
        }
        return changed;
    }

    public bool CreateCircle(Vector2 worldCenter, int radiusPx)
    {
        return CreateCircle(worldCenter, radiusPx, TerrainType.Created, null);
    }

    public bool CreateCircle(Vector2 worldCenter, int radiusPx, TerrainType terrainType)
    {
        return CreateCircle(worldCenter, radiusPx, terrainType, null);
    }

    public bool CreateCircle(
        Vector2 worldCenter,
        int radiusPx,
        TerrainType terrainType,
        IEnumerable<Collider2D> blockedColliders)
    {
        if(!ObjectHeadCommonAuthority.CanEditTerrain)return false;
        if (!EnsureInitialized() || radiusPx <= 0)
        {
            return false;
        }

        var exclusions = new List<int>();
        bool changed = CreateCircleInternal(worldCenter, radiusPx, terrainType, blockedColliders, exclusions);
        ApplyTextureAndDirtyChunks(changed);
        PublishOperation(
            changed,
            TerrainEditOperation.Circle(
                TerrainEditOperationKind.CreateCircle,
                WorldToPixel(worldCenter),
                radiusPx,
                terrainType).WithExclusions(exclusions));
        return changed;
    }

    public bool CreateCircleDeferred(
        Vector2 worldCenter,
        int radiusPx,
        TerrainType terrainType,
        IEnumerable<Collider2D> blockedColliders)
    {
        if(!ObjectHeadCommonAuthority.CanEditTerrain)return false;
        if (!EnsureInitialized() || radiusPx <= 0)
        {
            return false;
        }

        var exclusions = new List<int>();
        bool changed = CreateEllipseInternal(
            worldCenter,
            radiusPx,
            radiusPx,
            terrainType,
            blockedColliders, exclusions);
        PublishOperation(
            changed,
            TerrainEditOperation.Circle(
                TerrainEditOperationKind.CreateCircle,
                WorldToPixel(worldCenter),
                radiusPx,
                terrainType).WithExclusions(exclusions));
        return changed;
    }

    public bool CreateEllipseDeferred(
        Vector2 worldCenter,
        int radiusXPx,
        int radiusYPx,
        TerrainType terrainType,
        IEnumerable<Collider2D> blockedColliders)
    {
        if(!ObjectHeadCommonAuthority.CanEditTerrain)return false;
        if (!EnsureInitialized() || radiusXPx <= 0 || radiusYPx <= 0)
        {
            return false;
        }

        var exclusions = new List<int>();
        bool changed = CreateEllipseInternal(
            worldCenter,
            radiusXPx,
            radiusYPx,
            terrainType,
            blockedColliders, exclusions);
        PublishOperation(
            changed,
            TerrainEditOperation.Ellipse(
                TerrainEditOperationKind.CreateEllipse,
                WorldToPixel(worldCenter),
                radiusXPx,
                radiusYPx,
                terrainType).WithExclusions(exclusions));
        return changed;
    }

    public void FlushDeferredTerrainChanges()
    {
        if (!EnsureInitialized() || dirtyChunks.Count == 0)
        {
            return;
        }

        RefreshMaterialSurfaceArt();
        runtimeVisualTexture.Apply(false);
        runtimeCollisionTexture.Apply(false);
        RebuildDirtyChunks();
        TerrainChanged?.Invoke();
    }

    public bool CreateEarthMound(Vector2 point,IEnumerable<Collider2D> blocked)
    {
        if(!ObjectHeadCommonAuthority.CanEditTerrain || !EnsureInitialized())return false;
        var art=ObjectHeadTerrainStyle.Load();if(art==null)return false;
        var operation=TerrainEditOperation.Ellipse(TerrainEditOperationKind.CreateEarthMound,WorldToPixel(point),Mathf.RoundToInt(PixelsPerUnit*art.earthMoundSize.x),Mathf.RoundToInt(PixelsPerUnit*art.earthMoundSize.y),TerrainType.Created);
        var exclusions=new List<int>();bool changed=CreateEarthMoundInternal(operation,blocked,exclusions,null);
        ApplyTextureAndDirtyChunks(changed);PublishOperation(changed,operation.WithExclusions(exclusions));return changed;
    }
    private bool CreateEarthMoundInternal(TerrainEditOperation op,IEnumerable<Collider2D> blocked,List<int> exclusions,int[] replay)
    {
        int rx=Mathf.Clamp(op.radiusXPx,1,256),ry=Mathf.Clamp(op.radiusYPx,1,256),cursor=0;bool changed=false;
        var art=ObjectHeadTerrainStyle.Load();if(art==null)return false;
        for(int y=Mathf.Max(0,op.centerPixelY-Mathf.CeilToInt(ry*art.earthMoundDepth));y<=Mathf.Min(HeightPx-1,op.centerPixelY+ry);y++)
        for(int x=Mathf.Max(0,op.centerPixelX-rx);x<=Mathf.Min(WidthPx-1,op.centerPixelX+rx);x++)
        {
            float nx=(x-op.centerPixelX)/(float)rx;
            float top=art.earthMoundProfile.Evaluate(nx);
            if(y>op.centerPixelY+top*ry || terrainTypeMask[x,y]!=TerrainType.Empty)continue;
            int index=y*WidthPx+x;
            if(replay!=null){while(cursor<replay.Length && index>=(long)replay[cursor]+replay[cursor+1])cursor+=2;if(cursor<replay.Length && index>=replay[cursor])continue;}
            if(IsBlockedByCollider(PixelToWorld(new Vector2Int(x,y)),blocked)){RecordExcludedPixel(exclusions,index);continue;}
            terrainTypeMask[x,y]=TerrainType.Created;solidMask[x,y]=true;runtimeVisualTexture.SetPixel(x,y,new Color32(150,91,45,255));runtimeCollisionTexture.SetPixel(x,y,Color.white);MarkDirtyPixelAndNeighbors(x,y);changed=true;
        }
        return changed;
    }

    public bool CreateRibbon(Vector2 start,Vector2 direction,float length,int radius,IEnumerable<Collider2D> blocked)
    {
        if(!ObjectHeadCommonAuthority.CanEditTerrain || !EnsureInitialized() || length<=0 || radius<=0)return false;
        var operation=TerrainEditOperation.Bridge(WorldToPixel(start),direction,Mathf.RoundToInt(length*PixelsPerUnit),radius);
        operation.kind=TerrainEditOperationKind.CreateRibbon;
        var exclusions=new List<int>();bool changed=CreateRibbonInternal(operation,blocked,exclusions,null);
        ApplyTextureAndDirtyChunks(changed);PublishOperation(changed,operation.WithExclusions(exclusions));return changed;
    }
    private bool CreateRibbonInternal(TerrainEditOperation operation,IEnumerable<Collider2D> blocked,List<int> exclusions,int[] replay)
    {
        Vector2 start=new Vector2(operation.centerPixelX,operation.centerPixelY);
        Vector2 direction=new Vector2(operation.directionX,operation.directionY).normalized;
        if(direction.sqrMagnitude<.5f)return false;
        float length=Mathf.Clamp(operation.lengthPx,1,Mathf.Max(WidthPx,HeightPx)*2);
        int radius=Mathf.Clamp(operation.thicknessPx,1,128),cursor=0;Vector2 end=start+direction*length;
        int minX=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(start.x,end.x))-radius),maxX=Mathf.Min(WidthPx-1,Mathf.CeilToInt(Mathf.Max(start.x,end.x))+radius);
        int minY=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(start.y,end.y))-radius),maxY=Mathf.Min(HeightPx-1,Mathf.CeilToInt(Mathf.Max(start.y,end.y))+radius);
        bool changed=false;
        for(int y=minY;y<=maxY;y++)for(int x=minX;x<=maxX;x++)
        {
            Vector2 delta=new Vector2(x,y)-start;
            if((delta-direction*Mathf.Clamp(Vector2.Dot(delta,direction),0,length)).sqrMagnitude>radius*radius || terrainTypeMask[x,y]!=TerrainType.Empty)continue;
            int index=y*WidthPx+x;
            if(replay!=null)
            {
                while(cursor<replay.Length && index>=(long)replay[cursor]+replay[cursor+1])cursor+=2;
                if(cursor<replay.Length && index>=replay[cursor])continue;
            }
            if(IsBlockedByCollider(PixelToWorld(new Vector2Int(x,y)),blocked)){RecordExcludedPixel(exclusions,index);continue;}
            solidMask[x,y]=true;terrainTypeMask[x,y]=TerrainType.Created;
            runtimeVisualTexture.SetPixel(x,y,new Color32(150,91,45,255));runtimeCollisionTexture.SetPixel(x,y,Color.white);
            MarkDirtyPixelAndNeighbors(x,y);changed=true;
        }
        return changed;
    }

    public bool CreateBridge(Vector2 startWorld, Vector2 direction, float lengthWorldUnits, int thicknessPx)
    {
        if(!ObjectHeadCommonAuthority.CanEditTerrain)return false;
        if (!EnsureInitialized())
        {
            return false;
        }

        if (direction.sqrMagnitude < 0.0001f)
        {
            direction = Vector2.right;
        }

        direction.Normalize();
        int brushRadius = Mathf.Max(1, thicknessPx);
        float length = Mathf.Max(0f, lengthWorldUnits);
        bool changed = ApplyBridgeInternal(startWorld, direction, length, brushRadius);

        ApplyTextureAndDirtyChunks(changed);
        PublishOperation(
            changed,
            TerrainEditOperation.Bridge(
                WorldToPixel(startWorld),
                direction,
                Mathf.RoundToInt(length * PixelsPerUnit),
                brushRadius));
        return changed;
    }

    public bool ApplyOperation(TerrainEditOperation operation)
    {
        if (!EnsureInitialized())
        {
            return false;
        }

        if (!ValidExclusions(operation.excludedPixelRuns)) return false;

        Vector2 centerWorld = PixelToWorld(
            new Vector2Int(operation.centerPixelX, operation.centerPixelY));
        bool changed;
        switch (operation.kind)
        {
            case TerrainEditOperationKind.CreateEarthMound:
                changed=operation.radiusXPx>0 && operation.radiusYPx>0 && CreateEarthMoundInternal(operation,null,null,operation.excludedPixelRuns);
                break;
            case TerrainEditOperationKind.CreateRibbon:
                changed=operation.lengthPx>0 && operation.thicknessPx>0 &&
                    CreateRibbonInternal(operation,null,null,operation.excludedPixelRuns);
                break;
            case TerrainEditOperationKind.DestroyHorizontalBand:
                changed = operation.radiusYPx > 0 && operation.radiusYPx <= runtimeVisualTexture.height &&
                    DestroyHorizontalBandInternal(operation.centerPixelY, operation.radiusYPx);
                break;
            case TerrainEditOperationKind.DestroyCircle:
                changed = operation.radiusXPx > 0 &&
                          DestroyCircleInternal(centerWorld, operation.radiusXPx);
                break;

            case TerrainEditOperationKind.CreateCircle:
                changed = operation.radiusXPx > 0 &&
                          CreateCircleInternal(
                              centerWorld,
                              operation.radiusXPx,
                              operation.terrainType,
                              null, null, operation.excludedPixelRuns);
                break;

            case TerrainEditOperationKind.CreateEllipse:
                changed = operation.radiusXPx > 0 &&
                          operation.radiusYPx > 0 &&
                          CreateEllipseInternal(
                              centerWorld,
                              operation.radiusXPx,
                              operation.radiusYPx,
                              operation.terrainType,
                              null, null, operation.excludedPixelRuns);
                break;

            case TerrainEditOperationKind.CreateBridge:
                changed = ApplyBridgeInternal(
                    centerWorld,
                    new Vector2(operation.directionX, operation.directionY),
                    operation.lengthPx / (float)PixelsPerUnit,
                    operation.thicknessPx);
                break;

            default:
                return false;
        }

        changed |= networkForeground != null && networkForeground.ApplyTerrainOperation(operation);
        ApplyTextureAndDirtyChunks(changed);
        return changed;
    }

    private bool ApplyBridgeInternal(
        Vector2 startWorld,
        Vector2 direction,
        float lengthWorldUnits,
        int thicknessPx)
    {
        if (direction.sqrMagnitude < 0.0001f)
        {
            direction = Vector2.right;
        }

        direction.Normalize();
        int brushRadius = Mathf.Max(1, thicknessPx);
        float length = Mathf.Max(0f, lengthWorldUnits);
        int steps = Mathf.Max(1, Mathf.CeilToInt(length * PixelsPerUnit / brushRadius));
        bool changed = false;
        for (int i = 0; i <= steps; i++)
        {
            Vector2 point = startWorld + direction * (length * i / steps);
            changed |= CreateCircleInternal(point, brushRadius, TerrainType.Created, null);
        }

        return changed;
    }

    private void PublishOperation(bool changed, TerrainEditOperation operation)
    {
        // Covers can be destroyed even where the collision mask is already empty.
        changed |= networkForeground != null && networkForeground.ApplyTerrainOperation(operation);
        if (changed)
        {
            OperationApplied?.Invoke(operation);
        }
    }

    public void RebuildAllColliders()
    {
        if (chunks == null)
        {
            return;
        }

        for (int x = 0; x < chunks.GetLength(0); x++)
        {
            for (int y = 0; y < chunks.GetLength(1); y++)
            {
                chunks[x, y]?.RebuildColliders();
            }
        }

        dirtyChunks.Clear();
    }

    public void RebuildDirtyChunks()
    {
        foreach (TerrainChunk chunk in dirtyChunks)
        {
            chunk?.RebuildColliders();
        }

        dirtyChunks.Clear();
    }

    internal float SolidRatioInPixelRect(int x, int y, int width, int height)
    {
        int minX = Mathf.Clamp(x, 0, WidthPx);
        int minY = Mathf.Clamp(y, 0, HeightPx);
        int maxX = Mathf.Clamp(x + width, 0, WidthPx);
        int maxY = Mathf.Clamp(y + height, 0, HeightPx);
        int totalPixels = Mathf.Max(0, maxX - minX) * Mathf.Max(0, maxY - minY);
        if (totalPixels <= 0)
        {
            return 0f;
        }

        int solidPixels = 0;
        for (int py = minY; py < maxY; py++)
        {
            for (int px = minX; px < maxX; px++)
            {
                if (solidMask[px, py])
                {
                    solidPixels++;
                }
            }
        }

        return solidPixels / (float)totalPixels;
    }

    internal Vector2 PixelRectCenterToLocal(int x, int y, int width, int height)
    {
        return new Vector2((x + width * 0.5f) / PixelsPerUnit, (y + height * 0.5f) / PixelsPerUnit);
    }

    internal Vector2 PixelSizeToWorldSize(int width, int height)
    {
        return new Vector2(width / (float)PixelsPerUnit, height / (float)PixelsPerUnit);
    }

    private bool DestroyCircleInternal(Vector2 worldCenter, int radiusPx)
    {
        Vector2Int center = WorldToPixel(worldCenter);
        int radius = Mathf.Max(1, radiusPx);
        int radiusSquared = radius * radius;
        bool changed = false;
        int removed=0,cloudRemoved=0,iceRemoved=0;

        for (int y = center.y - radius; y <= center.y + radius; y++)
        {
            for (int x = center.x - radius; x <= center.x + radius; x++)
            {
                int dx = x - center.x;
                int dy = y - center.y;
                if (dx * dx + dy * dy > radiusSquared)
                {
                    continue;
                }

                Vector2Int pixel = new Vector2Int(x, y);
                if (!IsPixelInBounds(pixel))
                {
                    continue;
                }

                TerrainType currentType = terrainTypeMask[x, y];
                if (currentType != TerrainType.Base && currentType != TerrainType.Created && currentType != TerrainType.Cloud && currentType != TerrainType.Ice)
                {
                    continue;
                }

                solidMask[x, y] = false;
                removed++;if(currentType==TerrainType.Cloud)cloudRemoved++;if(currentType==TerrainType.Ice)iceRemoved++;
                terrainTypeMask[x, y] = TerrainType.Empty;
                runtimeVisualTexture.SetPixel(x, y, Color.clear);
                runtimeCollisionTexture.SetPixel(x, y, Color.clear);
                MarkDirtyPixelAndNeighbors(x, y);
                changed = true;
            }
        }

        if(changed)ObjectHeadMicroParticles.TerrainDestroyed(worldCenter,radiusPx/(float)PixelsPerUnit,cloudRemoved>removed/2,iceRemoved>removed/2);
        return changed;
    }

    private bool CreateCircleInternal(
        Vector2 worldCenter,
        int radiusPx,
        TerrainType terrainType,
        IEnumerable<Collider2D> blockedColliders,
        List<int> recordedExclusions = null,
        int[] replayExclusions = null)
    {
        return CreateEllipseInternal(
            worldCenter,
            radiusPx,
            radiusPx,
            terrainType,
            blockedColliders, recordedExclusions, replayExclusions);
    }

    private bool CreateEllipseInternal(
        Vector2 worldCenter,
        int radiusXPx,
        int radiusYPx,
        TerrainType terrainType,
        IEnumerable<Collider2D> blockedColliders,
        List<int> recordedExclusions = null,
        int[] replayExclusions = null)
    {
        Vector2Int center = WorldToPixel(worldCenter);
        int radiusX = Mathf.Max(1, radiusXPx);
        int radiusY = Mathf.Max(1, radiusYPx);
        Color fillColor = ColorForTerrainType(terrainType);
        var art=ObjectHeadPresentation.Load();
        Sprite stamp=null;
        bool changed = false;
        int exclusionCursor = 0;

        for (int y = center.y - radiusY; y <= center.y + radiusY; y++)
        {
            for (int x = center.x - radiusX; x <= center.x + radiusX; x++)
            {
                float normalizedX = (x - center.x) / (float)radiusX;
                float normalizedY = (y - center.y) / (float)radiusY;
                if (normalizedX * normalizedX + normalizedY * normalizedY > 1f)
                {
                    continue;
                }

                Vector2Int pixel = new Vector2Int(x, y);
                if (!IsPixelInBounds(pixel) || terrainTypeMask[x, y] != TerrainType.Empty)
                {
                    continue;
                }

                Vector2 worldPoint = PixelToWorld(pixel);
                int pixelIndex = y * WidthPx + x;
                if (replayExclusions != null)
                {
                    while (exclusionCursor < replayExclusions.Length &&
                           pixelIndex >= (long)replayExclusions[exclusionCursor] + replayExclusions[exclusionCursor + 1])
                        exclusionCursor += 2;
                    if (exclusionCursor < replayExclusions.Length && pixelIndex >= replayExclusions[exclusionCursor])
                        continue;
                }
                if (IsBlockedByCollider(worldPoint, blockedColliders))
                {
                    RecordExcludedPixel(recordedExclusions, pixelIndex);
                    continue;
                }

                Color pixelColor=fillColor;
                if(stamp!=null)
                {
                    Rect rect=stamp.rect;
                    float u=(normalizedX+1)*.5f,v=(normalizedY+1)*.5f;
                    pixelColor=stamp.texture.GetPixel(Mathf.Clamp((int)(rect.x+u*(rect.width-1)),0,stamp.texture.width-1),Mathf.Clamp((int)(rect.y+v*(rect.height-1)),0,stamp.texture.height-1));
                    if(pixelColor.a<.15f)continue;
                    pixelColor.a=1;
                }
                solidMask[x, y] = true;
                terrainTypeMask[x, y] = terrainType;
                runtimeVisualTexture.SetPixel(x, y, pixelColor);
                runtimeCollisionTexture.SetPixel(x, y, Color.white);
                MarkDirtyPixelAndNeighbors(x, y);
                changed = true;
            }
        }

        return changed;
    }

    private static void RecordExcludedPixel(List<int> runs, int pixel)
    {
        if (runs == null) return;
        int end = runs.Count;
        if (end > 0 && runs[end - 2] + runs[end - 1] == pixel) runs[end - 1]++;
        else { runs.Add(pixel); runs.Add(1); }
    }

    private bool ValidExclusions(int[] runs)
    {
        if (runs == null) return true;
        if (runs.Length % 2 != 0) return false;
        long previousEnd = 0, total = (long)WidthPx * HeightPx;
        for (int i = 0; i < runs.Length; i += 2)
        {
            long end = (long)runs[i] + runs[i + 1];
            if (runs[i] < previousEnd || runs[i + 1] <= 0 || end > total) return false;
            previousEnd = end;
        }
        return true;
    }

    private bool IsBlockedByCollider(Vector2 worldPoint, IEnumerable<Collider2D> blockedColliders)
    {
        if (blockedColliders == null)
        {
            return false;
        }

        foreach (Collider2D blockedCollider in blockedColliders)
        {
            if (blockedCollider == null || !blockedCollider.enabled)
            {
                continue;
            }

            Vector2 closestPoint = blockedCollider.ClosestPoint(worldPoint);
            if ((closestPoint - worldPoint).sqrMagnitude <=
                characterBuildClearanceWorld * characterBuildClearanceWorld)
            {
                return true;
            }
        }

        return false;
    }

    private void ApplyTextureAndDirtyChunks(bool changed)
    {
        if (!changed)
        {
            return;
        }

        RefreshMaterialSurfaceArt();
        runtimeVisualTexture.Apply(false);
        runtimeCollisionTexture.Apply(false);
        RebuildDirtyChunks();
        TerrainChanged?.Invoke();
    }

    private void BuildMasks()
    {
        int width = runtimeVisualTexture.width;
        int height = runtimeVisualTexture.height;
        solidMask = new bool[width, height];
        terrainTypeMask = new TerrainType[width, height];
        Color32[] collisionPixels = runtimeCollisionTexture.GetPixels32();
        Color32[] visualPixels = runtimeVisualTexture.GetPixels32();
        int alphaCutoff = Mathf.RoundToInt(maskAlphaThreshold * 255f);
        bool collisionTextureChanged = false;

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int pixelIndex = y * width + x;
                Color32 collisionPixel = collisionPixels[pixelIndex];
                Color32 visualPixel = visualPixels[pixelIndex];
                bool collisionSolid = collisionPixel.a > alphaCutoff;
                bool visibleTerrainSolid =
                    mergeVisibleTerrainIntoCollision &&
                    visualPixel.a > alphaCutoff;

                if (!collisionSolid && !visibleTerrainSolid)
                {
                    solidMask[x, y] = false;
                    terrainTypeMask[x, y] = TerrainType.Empty;
                    continue;
                }

                solidMask[x, y] = true;
                terrainTypeMask[x, y] = useIndestructibleTerrain &&
                    IsIndestructibleColor(collisionSolid ? collisionPixel : visualPixel)
                    ? TerrainType.Indestructible
                    : TerrainType.Base;

                if (!collisionSolid && visibleTerrainSolid)
                {
                    runtimeCollisionTexture.SetPixel(x, y, Color.white);
                    collisionTextureChanged = true;
                }
            }
        }

        if (collisionTextureChanged)
        {
            runtimeCollisionTexture.Apply(false);
            Debug.Log("Visible terrain pixels missing from the collision mask were merged as destructible solid terrain.");
        }
    }

    private static Texture2D CreateReadableRuntimeTexture(Texture2D texture)
    {
        Texture2D copy = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false);
        if (texture.isReadable)
        {
            copy.SetPixels32(texture.GetPixels32());
            copy.Apply(false);
            return copy;
        }

        RenderTexture previous = RenderTexture.active;
        RenderTexture temporary = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32);
        Graphics.Blit(texture, temporary);
        RenderTexture.active = temporary;
        copy.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
        copy.Apply(false);
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(temporary);
        return copy;
    }

    private static Texture2D CreateExpandedRuntimeTexture(
        Texture2D texture,
        float horizontalScale,
        int topPaddingPx)
    {
        Texture2D readable = CreateReadableRuntimeTexture(texture);
        int targetWidth = Mathf.Max(1, Mathf.RoundToInt(readable.width * Mathf.Max(1f, horizontalScale)));
        int targetHeight = readable.height + Mathf.Max(0, topPaddingPx);
        if (targetWidth == readable.width && targetHeight == readable.height)
        {
            return readable;
        }

        Texture2D expanded = new Texture2D(targetWidth, targetHeight, TextureFormat.RGBA32, false);
        Color32[] sourcePixels = readable.GetPixels32();
        Color32[] expandedPixels = new Color32[targetWidth * targetHeight];

        for (int y = 0; y < readable.height; y++)
        {
            int sourceRow = y * readable.width;
            int targetRow = y * targetWidth;
            for (int x = 0; x < targetWidth; x++)
            {
                int sourceX = Mathf.Clamp(
                    Mathf.FloorToInt((x + 0.5f) * readable.width / targetWidth),
                    0,
                    readable.width - 1);
                expandedPixels[targetRow + x] = sourcePixels[sourceRow + sourceX];
            }
        }

        expanded.SetPixels32(expandedPixels);
        expanded.Apply(false);
        if (Application.isPlaying) Destroy(readable);
        else DestroyImmediate(readable);
        return expanded;
    }

    private static bool IsIndestructibleColor(Color32 color)
    {
        int max = Mathf.Max(color.r, Mathf.Max(color.g, color.b));
        int min = Mathf.Min(color.r, Mathf.Min(color.g, color.b));
        return max - min <= 18 && max >= 70;
    }

    private Color ColorForTerrainType(TerrainType terrainType)
    {
        switch (terrainType)
        {
            case TerrainType.Created: return createdTerrainColor;
            case TerrainType.Cloud: return Color.white;
            case TerrainType.Ice: return new Color32(116,211,234,255);
            case TerrainType.Indestructible: return indestructibleTerrainColor;
            case TerrainType.Base: return baseTerrainColor;
            default: return Color.clear;
        }
    }

    private void ApplyRuntimeSprite()
    {
        if (terrainRenderer == null)
        {
            terrainRenderer = GetComponent<SpriteRenderer>();
        }

        if (runtimeSprite != null)
        {
            if (Application.isPlaying) Destroy(runtimeSprite);
            else DestroyImmediate(runtimeSprite);
        }

        runtimeSprite = Sprite.Create(
            runtimeVisualTexture,
            new Rect(0, 0, runtimeVisualTexture.width, runtimeVisualTexture.height),
            Vector2.zero,
            PixelsPerUnit,
            0,
            SpriteMeshType.FullRect);
        terrainRenderer.sprite = runtimeSprite;
        terrainRenderer.transform.position = new Vector3(terrainOriginWorld.x, terrainOriginWorld.y, terrainRenderer.transform.position.z);
    }

    private void BuildChunks()
    {
        if (chunkRoot == null)
        {
            GameObject chunkRootObject = new GameObject("TerrainChunkRoot");
            chunkRootObject.transform.SetParent(transform, false);
            chunkRoot = chunkRootObject.transform;
        }

        chunkRoot.position = new Vector3(terrainOriginWorld.x, terrainOriginWorld.y, 0f);
        ClearChunkChildren();
        int columns = Mathf.CeilToInt(WidthPx / (float)chunkSizePx);
        int rows = Mathf.CeilToInt(HeightPx / (float)chunkSizePx);
        chunks = new TerrainChunk[columns, rows];

        for (int y = 0; y < rows; y++)
        {
            for (int x = 0; x < columns; x++)
            {
                int pixelX = x * chunkSizePx;
                int pixelY = y * chunkSizePx;
                int width = Mathf.Min(chunkSizePx, WidthPx - pixelX);
                int height = Mathf.Min(chunkSizePx, HeightPx - pixelY);
                GameObject chunkObject = new GameObject($"TerrainChunk_{x}_{y}");
                chunkObject.transform.SetParent(chunkRoot, false);
                TerrainChunk chunk = chunkObject.AddComponent<TerrainChunk>();
                chunk.Initialize(
                    this,
                    new Vector2Int(x, y),
                    new RectInt(pixelX, pixelY, width, height),
                    collisionCellSizePx,
                    collisionSolidRatioThreshold);
                chunks[x, y] = chunk;
            }
        }
    }

    private void ClearChunkChildren()
    {
        if (chunkRoot == null)
        {
            return;
        }

        for (int i = chunkRoot.childCount - 1; i >= 0; i--)
        {
            Transform child = chunkRoot.GetChild(i);
            if (Application.isPlaying) Destroy(child.gameObject);
            else DestroyImmediate(child.gameObject);
        }
    }

    private bool TryBuildCharacterSpawnAtX(
        TerrainCharacterSpawnRequest request,
        float worldX,
        out Vector2 spawnWorld)
    {
        spawnWorld = Vector2.zero;
        if (!FindTerrainSurface(worldX, out Vector2 surface))
        {
            return false;
        }

        Vector2 extents = new Vector2(
            Mathf.Max(0.1f, request.colliderExtents.x),
            Mathf.Max(0.1f, request.colliderExtents.y));
        Vector2 candidate = new Vector2(
            worldX,
            surface.y + extents.y + Mathf.Clamp(request.spawnLiftWorld, 0.03f, 0.1f));

        if (candidate.y <= terrainOriginWorld.y + Mathf.Max(0f, request.waterPaddingWorld) ||
            !HasStableSurface(worldX, extents.x + 0.12f, request.maximumSurfaceHeightDifference) ||
            !IsTerrainAreaClear(candidate, extents, request.clearanceSampleStepWorld) ||
            IsExcluded(candidate, request.exclusions))
        {
            return false;
        }

        spawnWorld = candidate;
        return true;
    }

    private bool IsValidItemSpawnCandidate(
        TerrainItemSpawnRequest request,
        Vector2 candidate,
        float surfaceY)
    {
        Vector2 extents = new Vector2(
            Mathf.Max(0.1f, request.halfExtents.x),
            Mathf.Max(0.1f, request.halfExtents.y));
        if (surfaceY <= terrainOriginWorld.y + Mathf.Max(0f, request.waterPaddingWorld) ||
            !HasStableSurface(candidate.x, extents.x + 0.08f, request.maximumSurfaceHeightDifference) ||
            !IsTerrainAreaClear(candidate, extents, request.clearanceSampleStepWorld) ||
            IsExcluded(candidate, request.exclusions))
        {
            return false;
        }

        return true;
    }

    private bool HasStableSurface(float centerX, float halfWidth, float maximumHeightDifference)
    {
        float minY = float.PositiveInfinity;
        float maxY = float.NegativeInfinity;
        const int sampleCount = 5;
        for (int i = 0; i < sampleCount; i++)
        {
            float x = centerX + Mathf.Lerp(-halfWidth, halfWidth, i / (float)(sampleCount - 1));
            if (!FindTerrainSurface(x, out Vector2 surface))
            {
                return false;
            }

            minY = Mathf.Min(minY, surface.y);
            maxY = Mathf.Max(maxY, surface.y);
        }

        return maxY - minY <= Mathf.Max(0.05f, maximumHeightDifference);
    }

    private bool IsTerrainAreaClear(Vector2 center, Vector2 extents, float sampleStep)
    {
        float step = Mathf.Max(0.08f, sampleStep);
        float left = center.x - extents.x;
        float right = center.x + extents.x;
        float bottom = center.y - extents.y + 0.02f;
        float top = center.y + extents.y;

        for (float y = bottom; y <= top + 0.001f; y += step)
        {
            for (float x = left; x <= right + 0.001f; x += step)
            {
                if (IsSolidWorld(new Vector2(x, y)))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static bool IsExcluded(Vector2 candidate, List<TerrainSpawnExclusion> exclusions)
    {
        if (exclusions == null)
        {
            return false;
        }

        for (int i = 0; i < exclusions.Count; i++)
        {
            float distance = Mathf.Max(0f, exclusions[i].minimumDistance);
            if ((candidate - exclusions[i].position).sqrMagnitude < distance * distance)
            {
                return true;
            }
        }

        return false;
    }

    private void RefreshMaterialSurfaceArt()
    {
        if(surfaceMaxX<surfaceMinX)return;
        int minX=Mathf.Max(0,surfaceMinX-6),maxX=Mathf.Min(WidthPx-1,surfaceMaxX+6);
        int minY=Mathf.Max(0,surfaceMinY-6),maxY=Mathf.Min(HeightPx-1,surfaceMaxY+6);
        bool Empty(int x,int y)=>x<0 || y<0 || x>=WidthPx || y>=HeightPx || !solidMask[x,y];
        for(int y=minY;y<=maxY;y++)for(int x=minX;x<=maxX;x++)
        {
            var type=terrainTypeMask[x,y];if(type!=TerrainType.Cloud && type!=TerrainType.Ice && type!=TerrainType.Created)continue;
            bool rim=Empty(x-2,y)||Empty(x+2,y)||Empty(x,y-2)||Empty(x,y+2);
            Color32 color;
            if(rim)color=new Color32(31,48,53,255);
            else if(type==TerrainType.Cloud)
                color=Empty(x,y-5)?new Color32(210,225,222,255):new Color32(247,248,238,255);
            else if(type==TerrainType.Created)
            {
                bool top=Empty(x,y+5),seam=(x+2*y)%83<2 && y%37<11;
                int cellX=x/27,cellY=y/21,hash=cellX*73+cellY*37;
                float dx=x%27-(8+hash%9),dy=y%21-(7+hash%5),stone=dx*dx/20f+dy*dy/9f;
                bool rock=hash%3!=0 && stone<1.3f;
                bool stratum=(y+x/19)%23<1 && x%37<22;
                color=top?new Color32(190,131,68,255):rock?(stone> .8f?new Color32(84,63,44,255):new Color32(180,151,111,255)):
                    seam||stratum?new Color32(108,62,32,255):new Color32(150,91,45,255);
            }
            else
            {
                bool glint=Empty(x,y+5) || ((x+3*y)%79<2 && y%43<17);
                color=glint?new Color32(231,255,255,255):new Color32(116,211,234,255);
            }
            runtimeVisualTexture.SetPixel(x,y,color);MarkNetworkTileDirty(x,y);
        }
        surfaceMinX=surfaceMinY=int.MaxValue;surfaceMaxX=surfaceMaxY=-1;
    }

    private void MarkDirtyPixelAndNeighbors(int x, int y)
    {
        surfaceMinX=Mathf.Min(surfaceMinX,x);surfaceMinY=Mathf.Min(surfaceMinY,y);
        surfaceMaxX=Mathf.Max(surfaceMaxX,x);surfaceMaxY=Mathf.Max(surfaceMaxY,y);
        MarkNetworkTileDirty(x, y);
        MarkDirtyChunkAtPixel(x, y);
        int localX = ((x % chunkSizePx) + chunkSizePx) % chunkSizePx;
        int localY = ((y % chunkSizePx) + chunkSizePx) % chunkSizePx;
        int margin = collisionCellSizePx;

        if (localX < margin) MarkDirtyChunkAtPixel(x - margin, y);
        if (localX >= chunkSizePx - margin) MarkDirtyChunkAtPixel(x + margin, y);
        if (localY < margin) MarkDirtyChunkAtPixel(x, y - margin);
        if (localY >= chunkSizePx - margin) MarkDirtyChunkAtPixel(x, y + margin);
        if (localX < margin && localY < margin) MarkDirtyChunkAtPixel(x - margin, y - margin);
        if (localX < margin && localY >= chunkSizePx - margin) MarkDirtyChunkAtPixel(x - margin, y + margin);
        if (localX >= chunkSizePx - margin && localY < margin) MarkDirtyChunkAtPixel(x + margin, y - margin);
        if (localX >= chunkSizePx - margin && localY >= chunkSizePx - margin) MarkDirtyChunkAtPixel(x + margin, y + margin);
    }

    private void MarkDirtyChunkAtPixel(int x, int y)
    {
        if (chunks == null || chunks.Length == 0 || x < 0 || y < 0 || x >= WidthPx || y >= HeightPx)
        {
            return;
        }

        int chunkX = Mathf.Clamp(x / chunkSizePx, 0, chunks.GetLength(0) - 1);
        int chunkY = Mathf.Clamp(y / chunkSizePx, 0, chunks.GetLength(1) - 1);
        TerrainChunk chunk = chunks[chunkX, chunkY];
        if (chunk != null)
        {
            dirtyChunks.Add(chunk);
        }
    }

    private bool EnsureInitialized()
    {
        if (!initialized && visualSourceTexture != null)
        {
            InitializeTerrain();
        }

        return initialized && runtimeVisualTexture != null && solidMask != null && terrainTypeMask != null;
    }

    private static int NormalizeCollisionCellSize(int value)
    {
        return value <= 4 ? 4 : 8;
    }

    private void OnValidate()
    {
        pixelsPerUnit = Mathf.Max(1, pixelsPerUnit);
        horizontalExpansion = Mathf.Clamp(horizontalExpansion, 1f, 2.5f);
        upperSkyPaddingWorld = Mathf.Max(0f, upperSkyPaddingWorld);
        chunkSizePx = Mathf.Max(1, chunkSizePx);
        collisionCellSizePx = NormalizeCollisionCellSize(collisionCellSizePx);
        collisionSolidRatioThreshold = Mathf.Clamp01(collisionSolidRatioThreshold);
        maskAlphaThreshold = Mathf.Clamp01(maskAlphaThreshold);
        characterBuildClearanceWorld = Mathf.Max(0f, characterBuildClearanceWorld);
    }

    private void OnDrawGizmosSelected()
    {
        if (!drawChunkGizmos || WidthPx <= 0 || HeightPx <= 0)
        {
            return;
        }

        float worldWidth = WidthPx / (float)PixelsPerUnit;
        float worldHeight = HeightPx / (float)PixelsPerUnit;
        Vector3 origin = new Vector3(terrainOriginWorld.x, terrainOriginWorld.y, 0f);
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireCube(
            origin + new Vector3(worldWidth * 0.5f, worldHeight * 0.5f, 0f),
            new Vector3(worldWidth, worldHeight, 0f));
    }
}
