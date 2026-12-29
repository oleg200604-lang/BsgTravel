using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

public sealed class BattleMapScr
{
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