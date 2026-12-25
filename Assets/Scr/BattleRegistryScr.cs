using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class BattleRegistryScr
{
    // ==================================================
    // UNIT DATA
    // ==================================================

    public sealed class UnitData
    {
        public ChapterMoveScr Movement { get; internal set; }
        public ChapterScr State { get; internal set; }
        public ChapterAttackScr Attack { get; internal set; }
        public ChapterReactionScr Reaction { get; internal set; }
        public ChapterCyberneticScr Cybernetic { get; internal set; }

        public TeamScr Team { get; internal set; }
        public int TeamIndex { get; internal set; }

        public Vector3Int Cell { get; internal set; }

        public bool IsAlive =>
            State != null &&
            !State.IsDead;

        public bool IsActive =>
            IsAlive &&
            Movement != null &&
            Movement.gameObject.activeInHierarchy;
    }

    // ==================================================
    // REGISTRY
    // ==================================================

    private readonly Dictionary<Vector3Int, UnitData>
        occupiedCells = new();

    private readonly Dictionary<ChapterMoveScr, UnitData>
        registeredUnits = new();

    private readonly List<UnitData>
        units = new();

    private readonly Dictionary<int, List<UnitData>>
        teamUnits = new();

    public IReadOnlyList<UnitData> Units => units;

    public int Count => units.Count;

    public int Version { get; private set; }

    // ==================================================
    // EVENTS
    // ==================================================

    public event Action<UnitData> OnUnitRegistered;
    public event Action<UnitData> OnUnitRemoved;

    public event Action<UnitData, Vector3Int, Vector3Int>
        OnUnitMoved;

    public event Action OnRegistryChanged;

    // ==================================================
    // CELL NORMALIZATION
    // ==================================================

    private static Vector3Int NormalizeCell(
        Vector3Int cell)
    {
        cell.z = 0;

        return cell;
    }

    // ==================================================
    // REGISTRATION
    // ==================================================

    public bool Register(
        ChapterMoveScr unit,
        TeamScr team,
        int teamIndex)
    {
        if (unit == null ||
            team == null ||
            teamIndex < 0)
            return false;

        if (registeredUnits.ContainsKey(unit))
            return false;

        ChapterScr state =
            unit.GetComponent<ChapterScr>();

        if (state == null || state.IsDead)
            return false;

        Vector3Int cell =
            NormalizeCell(unit.CurrentCell);

        if (IsCellOccupied(cell))
        {
            Debug.LogError(
                $"Cannot register {unit.name}. " +
                $"Cell {cell} is occupied.",
                unit
            );

            return false;
        }

        UnitData data = new UnitData
        {
            Movement = unit,
            State = state,

            Attack =
                unit.GetComponent<ChapterAttackScr>(),

            Reaction =
                unit.GetComponent<ChapterReactionScr>(),

            Cybernetic =
                unit.GetComponent<ChapterCyberneticScr>(),

            Team = team,
            TeamIndex = teamIndex,
            Cell = cell
        };

        registeredUnits.Add(unit, data);

        occupiedCells.Add(cell, data);

        units.Add(data);

        if (!teamUnits.TryGetValue(
                teamIndex,
                out List<UnitData> members))
        {
            members = new List<UnitData>();

            teamUnits.Add(
                teamIndex,
                members
            );
        }

        members.Add(data);

        // Automatically track movement.

        unit.OnCellEntered += HandleCellEntered;

        Version++;

        OnUnitRegistered?.Invoke(data);

        OnRegistryChanged?.Invoke();

        return true;
    }

    // ==================================================
    // REMOVAL
    // ==================================================

    public bool Unregister(ChapterMoveScr unit)
    {
        if (unit == null ||
            !registeredUnits.TryGetValue(
                unit,
                out UnitData data))
            return false;

        unit.OnCellEntered -= HandleCellEntered;

        if (occupiedCells.TryGetValue(
                data.Cell,
                out UnitData occupant) &&
            occupant == data)
        {
            occupiedCells.Remove(data.Cell);
        }

        registeredUnits.Remove(unit);

        units.Remove(data);

        if (teamUnits.TryGetValue(
                data.TeamIndex,
                out List<UnitData> members))
        {
            members.Remove(data);

            if (members.Count == 0)
            {
                teamUnits.Remove(
                    data.TeamIndex
                );
            }
        }

        Version++;

        OnUnitRemoved?.Invoke(data);

        OnRegistryChanged?.Invoke();

        return true;
    }

    // ==================================================
    // MOVEMENT
    // ==================================================

    private void HandleCellEntered(
        ChapterMoveScr unit,
        Vector3Int cell)
    {
        UpdatePosition(unit, cell);
    }

    public bool UpdatePosition(
        ChapterMoveScr unit,
        Vector3Int newCell)
    {
        if (unit == null ||
            !registeredUnits.TryGetValue(
                unit,
                out UnitData data))
            return false;

        newCell = NormalizeCell(newCell);

        Vector3Int oldCell = data.Cell;

        if (oldCell == newCell)
            return true;

        // Never overwrite another unit.

        if (occupiedCells.TryGetValue(
                newCell,
                out UnitData occupant) &&
            occupant != data)
        {
            Debug.LogError(
                $"Position conflict: {unit.name} " +
                $"cannot enter {newCell}.",
                unit
            );

            return false;
        }

        if (occupiedCells.TryGetValue(
                oldCell,
                out UnitData oldOccupant) &&
            oldOccupant == data)
        {
            occupiedCells.Remove(oldCell);
        }

        data.Cell = newCell;

        occupiedCells[newCell] = data;

        Version++;

        OnUnitMoved?.Invoke(
            data,
            oldCell,
            newCell
        );

        OnRegistryChanged?.Invoke();

        return true;
    }

    // ==================================================
    // POSITION QUERIES
    // ==================================================

    public UnitData GetUnitAt(Vector3Int cell)
    {
        cell = NormalizeCell(cell);

        return occupiedCells.TryGetValue(
            cell,
            out UnitData data
        )
            ? data
            : null;
    }

    public ChapterMoveScr GetChapterAt(
        Vector3Int cell)
    {
        return GetUnitAt(cell)?.Movement;
    }

    public ChapterScr GetStateAt(
        Vector3Int cell)
    {
        return GetUnitAt(cell)?.State;
    }

    public bool IsCellOccupied(
        Vector3Int cell,
        ChapterMoveScr ignore = null)
    {
        UnitData data = GetUnitAt(cell);

        return data != null &&
               data.Movement != ignore;
    }

    // ==================================================
    // UNIT QUERIES
    // ==================================================

    public UnitData GetUnit(
        ChapterMoveScr unit)
    {
        if (unit == null)
            return null;

        return registeredUnits.TryGetValue(
            unit,
            out UnitData data
        )
            ? data
            : null;
    }

    public bool Contains(ChapterMoveScr unit)
    {
        return unit != null &&
               registeredUnits.ContainsKey(unit);
    }

    public ChapterScr GetState(
        ChapterMoveScr unit)
    {
        return GetUnit(unit)?.State;
    }

    public Vector3Int GetPosition(
        ChapterMoveScr unit)
    {
        UnitData data = GetUnit(unit);

        if (data == null)
        {
            throw new InvalidOperationException(
                "Unit is not registered."
            );
        }

        return data.Cell;
    }

    public bool TryGetPosition(
        ChapterMoveScr unit,
        out Vector3Int cell)
    {
        UnitData data = GetUnit(unit);

        if (data == null)
        {
            cell = default;

            return false;
        }

        cell = data.Cell;

        return true;
    }

    // ==================================================
    // TEAM QUERIES
    // ==================================================

    public TeamScr GetTeam(
        ChapterMoveScr unit)
    {
        return GetUnit(unit)?.Team;
    }

    public int GetTeamIndex(
        ChapterMoveScr unit)
    {
        return GetUnit(unit)?.TeamIndex ?? -1;
    }

    public IReadOnlyList<UnitData> GetTeamUnits(
        int teamIndex)
    {
        if (teamUnits.TryGetValue(
                teamIndex,
                out List<UnitData> members))
        {
            return members;
        }

        return Array.Empty<UnitData>();
    }

    public bool IsAlly(
        ChapterMoveScr owner,
        ChapterMoveScr target)
    {
        UnitData a = GetUnit(owner);
        UnitData b = GetUnit(target);

        return a != null &&
               b != null &&
               a.TeamIndex == b.TeamIndex;
    }

    public bool IsEnemy(
        ChapterMoveScr owner,
        ChapterMoveScr target)
    {
        UnitData a = GetUnit(owner);
        UnitData b = GetUnit(target);

        if (a == null ||
            b == null ||
            a.TeamIndex == b.TeamIndex ||
            a.Team == null ||
            a.Team.enemy == null)
            return false;

        foreach (int enemyIndex in a.Team.enemy)
        {
            if (enemyIndex == b.TeamIndex)
                return true;
        }

        return false;
    }

    public bool IsNeutral(
        ChapterMoveScr owner,
        ChapterMoveScr target)
    {
        if (!Contains(owner) ||
            !Contains(target))
            return false;

        return !IsAlly(owner, target) &&
               !IsEnemy(owner, target);
    }

    // ==================================================
    // TEAM TRANSFER
    // ==================================================

    public bool ChangeTeam(
        ChapterMoveScr unit,
        TeamScr newTeam,
        int newTeamIndex)
    {
        UnitData data = GetUnit(unit);

        if (data == null ||
            newTeam == null ||
            newTeamIndex < 0)
            return false;

        if (data.TeamIndex == newTeamIndex)
            return data.Team == newTeam;

        if (teamUnits.TryGetValue(
                data.TeamIndex,
                out List<UnitData> oldMembers))
        {
            oldMembers.Remove(data);

            if (oldMembers.Count == 0)
            {
                teamUnits.Remove(
                    data.TeamIndex
                );
            }
        }

        if (data.Team != null)
        {
            data.Team.chapter?.Remove(unit);
        }

        data.Team = newTeam;
        data.TeamIndex = newTeamIndex;

        unit.team = newTeam;

        if (newTeam.chapter == null)
        {
            newTeam.chapter =
                new List<ChapterMoveScr>();
        }

        if (!newTeam.chapter.Contains(unit))
        {
            newTeam.chapter.Add(unit);
        }

        if (!teamUnits.TryGetValue(
                newTeamIndex,
                out List<UnitData> newMembers))
        {
            newMembers = new List<UnitData>();

            teamUnits.Add(
                newTeamIndex,
                newMembers
            );
        }

        newMembers.Add(data);

        Version++;

        OnRegistryChanged?.Invoke();

        return true;
    }

    // ==================================================
    // AREA QUERIES
    // ==================================================

    public void GetUnitsInRadius(
        Vector3Int center,
        float radius,
        List<UnitData> result)
    {
        if (result == null)
            throw new ArgumentNullException(
                nameof(result)
            );

        result.Clear();

        center = NormalizeCell(center);

        radius = Mathf.Max(0f, radius);

        float radiusSquared =
            radius * radius;

        foreach (UnitData data in units)
        {
            if (!data.IsActive)
                continue;

            Vector3Int delta =
                data.Cell - center;

            if (delta.sqrMagnitude <= radiusSquared)
            {
                result.Add(data);
            }
        }
    }

    public void GetEnemiesInRadius(
        ChapterMoveScr owner,
        float radius,
        List<UnitData> result)
    {
        if (result == null)
            throw new ArgumentNullException(
                nameof(result)
            );

        result.Clear();

        UnitData source = GetUnit(owner);

        if (source == null)
            return;

        radius = Mathf.Max(0f, radius);

        float radiusSquared =
            radius * radius;

        foreach (UnitData data in units)
        {
            if (!data.IsActive ||
                !IsEnemy(owner, data.Movement))
                continue;

            Vector3Int delta =
                data.Cell - source.Cell;

            if (delta.sqrMagnitude <= radiusSquared)
            {
                result.Add(data);
            }
        }
    }

    // ==================================================
    // TEAM COUNTERS
    // ==================================================

    public int CountAlive(int teamIndex)
    {
        if (!teamUnits.TryGetValue(
                teamIndex,
                out List<UnitData> members))
            return 0;

        int count = 0;

        foreach (UnitData data in members)
        {
            if (data.IsAlive)
                count++;
        }

        return count;
    }

    public int CountCombatants(int teamIndex)
    {
        if (!teamUnits.TryGetValue(
                teamIndex,
                out List<UnitData> members))
            return 0;

        int count = 0;

        foreach (UnitData data in members)
        {
            if (data.IsAlive &&
                !data.State.IsCritical)
            {
                count++;
            }
        }

        return count;
    }

    // ==================================================
    // CLEANUP
    // ==================================================

    public void Clear()
    {
        foreach (UnitData data in units)
        {
            if (data.Movement != null)
            {
                data.Movement.OnCellEntered -=
                    HandleCellEntered;
            }
        }

        occupiedCells.Clear();
        registeredUnits.Clear();
        teamUnits.Clear();
        units.Clear();

        Version++;

        OnRegistryChanged?.Invoke();
    }
}