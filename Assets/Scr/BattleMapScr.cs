using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

public sealed class BattleMapScr
{
    private const float RayEpsilon = 0.00001f;

    private static readonly Vector3Int[] CardinalDirections =
    {
    Vector3Int.right,
    Vector3Int.left,
    Vector3Int.up,
    Vector3Int.down
};

    private static readonly Vector2[] ExposurePoints =
    {
    Vector2.zero,

    Vector2.right,
    Vector2.left,
    Vector2.up,
    Vector2.down,

    new Vector2(1f, 1f),
    new Vector2(-1f, 1f),
    new Vector2(1f, -1f),
    new Vector2(-1f, -1f)
};
    public bool HasLineOfSight(
    Vector3Int origin,
    Vector3Int target,
    bool allowPeeking = true,
    float peekOffset = 0.5f,
    float exposureRadius = 0.45f)
    {
        origin.z = 0;
        target.z = 0;

        if (origin == target)
            return true;

        if (!HasFloor(target) &&
            !IsStaticWall(target))
            return false;

        Vector2 originCenter = CellCenter(origin);

        Vector2 targetCenter = CellCenter(target);

        // Fast path:
        // Most open cells require only one ray.

        if (TraceRay(
                originCenter,
                targetCenter,
                false,
                null,
                true))
            return true;

        float radius = Mathf.Clamp(
            exposureRadius,
            0f,
            0.49f
        );

        CollectPeekPositions(
            origin,
            target,
            allowPeeking,
            peekOffset,
            visionOrigins
        );

        foreach (Vector2 from in visionOrigins)
        {
            foreach (Vector2 offset in ExposurePoints)
            {
                // The central ray was already checked.

                if (from == originCenter &&
                    offset == Vector2.zero)
                    continue;

                Vector2 to =
                    targetCenter + offset * radius;

                if (TraceRay(
                        from,
                        to,
                        false,
                        null,
                        true))
                    return true;
            }
        }

        return false;
    }
    private readonly List<Vector2> visionOrigins =
        new List<Vector2>(9);
    private Tilemap tilemap;
    private Tilemap solidmap;

    // ==================================================
    // DATA
    // ==================================================

    private readonly Dictionary<TileBase, CellData>
        definitions = new Dictionary<TileBase, CellData>();

    private readonly Dictionary<Vector3Int, int>
        damagedCells = new Dictionary<Vector3Int, int>();

    private readonly Dictionary<Vector3Int, TileBase>
        originalTiles = new Dictionary<Vector3Int, TileBase>();

    public int Version { get; private set; }

    public bool IsInitialized => tilemap != null;

    public event Action<Vector3Int> OnCellChanged;

    // ==================================================
    // INITIALIZATION
    // ==================================================

    public void Initialize(
        Tilemap floor,
        Tilemap solid,
        IEnumerable<CellData> cellDefinitions)
    {
        Clear();

        tilemap = floor;
        solidmap = solid;

        if (cellDefinitions == null)
            return;

        foreach (CellData data in cellDefinitions)
        {
            RegisterDefinition(data);
        }
    }

    private void RegisterDefinition(CellData data)
    {
        if (data == null || data.tile == null)
            return;

        if (definitions.TryGetValue(
                data.tile,
                out CellData existing))
        {
            if (existing != data)
            {
                Debug.LogWarning(
                    $"Duplicate CellData for tile: {data.tile.name}"
                );
            }

            return;
        }

        definitions.Add(data.tile, data);

        RegisterDefinition(data.destroyedCell);
    }

    private Vector3Int NormalizeCell(Vector3Int cell)
    {
        cell.z = 0;
        return cell;
    }

    // ==================================================
    // CELL DATA
    // ==================================================

    public bool HasFloor(Vector3Int cell)
    {
        cell = NormalizeCell(cell);

        return tilemap != null &&
               tilemap.HasTile(cell);
    }

    public bool IsStaticWall(Vector3Int cell)
    {
        cell = NormalizeCell(cell);

        return solidmap != null &&
               solidmap.HasTile(cell);
    }

    public CellData GetCellData(Vector3Int cell)
    {
        if (!IsInitialized)
            return null;

        cell = NormalizeCell(cell);

        TileBase tile = tilemap.GetTile(cell);

        if (tile == null)
            return null;

        definitions.TryGetValue(
            tile,
            out CellData data
        );

        return data;
    }

    // ==================================================
    // MOVEMENT
    // ==================================================
    public static Vector2 CellCenter(Vector3Int cell)
    {
        return new Vector2(
            cell.x + 0.5f,
            cell.y + 0.5f
        );
    }

    public static Vector3Int PointToCell(Vector2 point)
    {
        return new Vector3Int(
            Mathf.FloorToInt(point.x),
            Mathf.FloorToInt(point.y),
            0
        );
    }

    public bool TraceRay(
    Vector2 from,
    Vector2 to,
    bool penetrating,
    List<Vector3Int> cells = null,
    bool allowBlockedTarget = false)
    {
        cells?.Clear();

        Vector3Int current = PointToCell(from);

        Vector3Int end = PointToCell(to);

        if (IsShotBlocked(current, penetrating))
            return false;

        Vector2 delta = to - from;

        int stepX = delta.x > 0f ? 1 :
                    delta.x < 0f ? -1 : 0;

        int stepY = delta.y > 0f ? 1 :
                    delta.y < 0f ? -1 : 0;

        float tDeltaX = stepX == 0
            ? float.PositiveInfinity
            : 1f / Mathf.Abs(delta.x);

        float tDeltaY = stepY == 0
            ? float.PositiveInfinity
            : 1f / Mathf.Abs(delta.y);

        float boundaryX = stepX > 0
            ? current.x + 1f
            : current.x;

        float boundaryY = stepY > 0
            ? current.y + 1f
            : current.y;

        float tMaxX = stepX == 0
            ? float.PositiveInfinity
            : (boundaryX - from.x) / delta.x;

        float tMaxY = stepY == 0
            ? float.PositiveInfinity
            : (boundaryY - from.y) / delta.y;

        int maxSteps =
            Mathf.Abs(end.x - current.x) +
            Mathf.Abs(end.y - current.y) + 2;

        for (int i = 0; i < maxSteps; i++)
        {
            if (current == end)
                return true;

            bool crossX = current.x != end.x;

            bool crossY = current.y != end.y;

            // Exact corner intersection.

            if (crossX &&
                crossY &&
                Mathf.Abs(tMaxX - tMaxY) <= RayEpsilon)
            {
                Vector3Int sideX = current +
                    new Vector3Int(stepX, 0, 0);

                Vector3Int sideY = current +
                    new Vector3Int(0, stepY, 0);

                if (IsShotBlocked(sideX, penetrating) ||
                    IsShotBlocked(sideY, penetrating))
                    return false;

                current.x += stepX;
                current.y += stepY;

                tMaxX += tDeltaX;
                tMaxY += tDeltaY;
            }
            else if (crossX &&
                     (!crossY || tMaxX < tMaxY))
            {
                current.x += stepX;

                tMaxX += tDeltaX;
            }
            else
            {
                current.y += stepY;

                tMaxY += tDeltaY;
            }

            bool allowedEnd =
                allowBlockedTarget &&
                current == end;

            if (!allowedEnd &&
                IsShotBlocked(current, penetrating))
                return false;

            cells?.Add(current);
        }

        return current == end;
    }


    public bool IsWalkable(Vector3Int cell)
    {
        if (!HasFloor(cell) ||
            IsStaticWall(cell))
            return false;

        CellData data = GetCellData(cell);

        return data == null ||
               !data.blocksMovement;
    }

    public float GetMovementMultiplier(Vector3Int cell)
    {
        CellData data = GetCellData(cell);

        if (data == null)
            return 1f;

        return Mathf.Max(
            0.01f,
            data.movementMultiplier
        );
    }

    // ==================================================
    // COMBAT
    // ==================================================

    public bool IsShotBlocked(
        Vector3Int cell,
        bool penetrating = false)
    {
        if (IsStaticWall(cell))
            return !penetrating;

        if (!HasFloor(cell))
            return true;

        CellData data = GetCellData(cell);

        if (data == null)
            return false;

        return data.blocksShot &&
               !penetrating;
    }

    public float GetCoverPenalty(Vector3Int cell)
    {
        CellData data = GetCellData(cell);

        return data != null
            ? Mathf.Max(0f, data.coverPenalty)
            : 0f;
    }

    // ==================================================
    // HEALTH
    // ==================================================

    public bool IsDestructible(Vector3Int cell)
    {
        if (IsStaticWall(cell))
            return false;

        CellData data = GetCellData(cell);

        return data != null &&
               data.IsDestructible;
    }

    public int GetMaxHealth(Vector3Int cell)
    {
        CellData data = GetCellData(cell);

        return data != null
            ? Mathf.Max(0, data.maxHealth)
            : 0;
    }

    public int GetHealth(Vector3Int cell)
    {
        cell = NormalizeCell(cell);

        int maxHealth = GetMaxHealth(cell);

        if (maxHealth <= 0)
            return 0;

        if (damagedCells.TryGetValue(
                cell,
                out int health))
        {
            return Mathf.Clamp(
                health,
                0,
                maxHealth
            );
        }

        return maxHealth;
    }

    // ==================================================
    // CONSTRUCTION
    // ==================================================

    public bool CanBuild(
        Vector3Int cell,
        CellData data)
    {
        if (data == null ||
            data.tile == null ||
            !IsWalkable(cell))
            return false;

        cell = NormalizeCell(cell);

        if (originalTiles.ContainsKey(cell))
            return false;

        CellData current = GetCellData(cell);

        if (current != null &&
            current.IsDestructible)
            return false;

        return tilemap.GetTile(cell) != data.tile;
    }

    public bool BuildCell(
        Vector3Int cell,
        CellData data)
    {
        cell = NormalizeCell(cell);

        if (!CanBuild(cell, data))
            return false;

        RegisterDefinition(data);

        originalTiles[cell] =
            tilemap.GetTile(cell);

        damagedCells.Remove(cell);

        tilemap.SetTile(
            cell,
            data.tile
        );

        NotifyChanged(cell);

        return true;
    }

    // ==================================================
    // REPLACE CELL
    // ==================================================

    public bool SetCell(
        Vector3Int cell,
        CellData data)
    {
        if (!IsInitialized ||
            data == null ||
            data.tile == null ||
            IsStaticWall(cell))
            return false;

        cell = NormalizeCell(cell);

        RegisterDefinition(data);

        damagedCells.Remove(cell);
        originalTiles.Remove(cell);

        tilemap.SetTile(
            cell,
            data.tile
        );

        NotifyChanged(cell);

        return true;
    }

    // ==================================================
    // DAMAGE
    // ==================================================

    public bool DamageCell(
        Vector3Int cell,
        int damage)
    {
        cell = NormalizeCell(cell);

        if (damage <= 0 ||
            !IsDestructible(cell))
            return false;

        int health = GetHealth(cell);

        if (damage >= health)
        {
            return DestroyCell(cell);
        }

        damagedCells[cell] =
            health - damage;

        NotifyChanged(cell);

        return true;
    }

    // ==================================================
    // REPAIR
    // ==================================================

    public bool RepairCell(
        Vector3Int cell,
        int amount)
    {
        cell = NormalizeCell(cell);

        if (amount <= 0 ||
            !IsDestructible(cell))
            return false;

        int health = GetHealth(cell);

        int maxHealth = GetMaxHealth(cell);

        if (health >= maxHealth)
            return false;

        int repairedHealth =
            health + Mathf.Min(
                amount,
                maxHealth - health
            );

        if (repairedHealth >= maxHealth)
        {
            damagedCells.Remove(cell);
        }
        else
        {
            damagedCells[cell] =
                repairedHealth;
        }

        NotifyChanged(cell);

        return true;
    }

    // ==================================================
    // DESTRUCTION
    // ==================================================

    public bool DestroyCell(Vector3Int cell)
    {
        cell = NormalizeCell(cell);

        if (!IsDestructible(cell))
            return false;

        CellData data = GetCellData(cell);

        TileBase replacement = null;

        // Explicit destroyed version.

        if (data.destroyedCell != null &&
            data.destroyedCell.tile != null)
        {
            RegisterDefinition(
                data.destroyedCell
            );

            replacement =
                data.destroyedCell.tile;
        }

        // Restore the original surface.

        else if (originalTiles.TryGetValue(
                     cell,
                     out TileBase original))
        {
            replacement = original;
        }

        if (replacement == null)
        {
            Debug.LogWarning(
                $"No destroyed tile or original surface at {cell}"
            );

            return false;
        }

        damagedCells.Remove(cell);
        originalTiles.Remove(cell);

        tilemap.SetTile(
            cell,
            replacement
        );

        NotifyChanged(cell);

        return true;
    }

    // ==================================================
    // REMOVE CONSTRUCTION
    // ==================================================

    public bool RemoveConstruction(Vector3Int cell)
    {
        cell = NormalizeCell(cell);

        if (!IsInitialized ||
            !originalTiles.TryGetValue(
                cell,
                out TileBase original))
            return false;

        damagedCells.Remove(cell);
        originalTiles.Remove(cell);

        tilemap.SetTile(
            cell,
            original
        );

        NotifyChanged(cell);

        return true;
    }

    // ==================================================
    // EVENTS
    // ==================================================

    public void CollectPeekPositions(
    Vector3Int origin,
    Vector3Int target,
    bool allowPeeking,
    float peekOffset,
    List<Vector2> result)
    {
        result.Clear();

        Vector2 center = CellCenter(origin);

        result.Add(center);

        if (!allowPeeking || peekOffset <= 0f)
            return;

        float offset = Mathf.Clamp(
            peekOffset,
            0f,
            0.499f
        );

        Vector3Int toTarget = target - origin;

        foreach (Vector3Int direction in CardinalDirections)
        {
            Vector3Int wall = origin + direction;

            bool hasObstacle =
                IsStaticWall(wall) ||
                (HasFloor(wall) &&
                 IsShotBlocked(wall));

            if (!hasObstacle)
                continue;

            if (Vector3.Dot(
                    (Vector3)direction,
                    (Vector3)toTarget) <= 0f)
                continue;

            Vector3Int side = new Vector3Int(
                -direction.y,
                direction.x,
                0
            );

            for (int sign = -1; sign <= 1; sign += 2)
            {
                Vector3Int peekDirection =
                    side * sign;

                Vector3Int adjacent =
                    origin + peekDirection;

                Vector3Int wallEdge =
                    wall + peekDirection;

                if (IsShotBlocked(adjacent) ||
                    IsShotBlocked(wallEdge))
                    continue;

                Vector2 point = center +
                    new Vector2(
                        peekDirection.x,
                        peekDirection.y
                    ) * offset;

                if (!result.Contains(point))
                    result.Add(point);
            }
        }
    }

    private void NotifyChanged(Vector3Int cell)
    {
        Version++;

        OnCellChanged?.Invoke(cell);
    }

    // ==================================================
    // CLEANUP
    // ==================================================

    public void Clear()
    {
        definitions.Clear();
        damagedCells.Clear();
        originalTiles.Clear();

        tilemap = null;
        solidmap = null;

        Version++;
    }
}