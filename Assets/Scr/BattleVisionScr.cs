using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

public sealed class BattleVisionScr
{
    // ==================================================
    // VISION STATES
    // ==================================================

    public enum Visibility
    {
        Hidden,
        Detected,
        Visible
    }

    private sealed class TeamVision
    {
        public readonly HashSet<Vector3Int> visible =
            new HashSet<Vector3Int>();

        public readonly HashSet<Vector3Int> detected =
            new HashSet<Vector3Int>();
    }

    // ==================================================
    // REFERENCES
    // ==================================================

    private BattleManagerScr battle;

    private Tilemap fogmap;

    private TileBase fogTile;

    private float fogAlpha;

    private bool initialized;

    private bool dirty = true;

    private bool refreshing;

    public int Version { get; private set; }

    public event Action OnVisionChanged;

    // ==================================================
    // CACHE
    // ==================================================

    private readonly Dictionary<int, TeamVision>
        teamVision =
            new Dictionary<int, TeamVision>();

    private readonly HashSet<ChapterScr>
        subscribedStates =
            new HashSet<ChapterScr>();

    private readonly HashSet<Vector3Int>
        mapCells =
            new HashSet<Vector3Int>();

    private readonly HashSet<Vector3Int>
        clearFogCells =
            new HashSet<Vector3Int>();

    private readonly List<Vector3Int>
        changedCells =
            new List<Vector3Int>();

    // ==================================================
    // INITIALIZATION
    // ==================================================

    public void Initialize(
        BattleManagerScr manager,
        Tilemap fog,
        TileBase tile,
        float alpha)
    {
        Dispose();

        battle = manager;

        fogmap = fog;

        fogTile = tile;

        fogAlpha = Mathf.Clamp01(alpha);

        if (battle == null ||
            battle.tilemap == null ||
            battle.rules == null)
            return;

        initialized = true;

        battle.Registry.OnUnitRegistered +=
            HandleUnitRegistered;

        battle.Registry.OnUnitRemoved +=
            HandleUnitRemoved;

        battle.Registry.OnRegistryChanged +=
            Invalidate;

        battle.Map.OnCellChanged +=
            HandleMapChanged;

        foreach (var unit in battle.Registry.Units)
        {
            Subscribe(unit.State);
        }

        InitializeFog();

        Invalidate();

        Refresh();
    }

    // ==================================================
    // EVENTS
    // ==================================================

    private void RefreshUnits()
    {
        TeamVision player =
            GetTeamVision(battle.playerTeam);

        foreach (var unit in battle.Registry.Units)
        {
            if (!unit.IsActive ||
                unit.Movement.puppet == null)
                continue;

            Visibility visibility =
                Visibility.Hidden;

            if (unit.TeamIndex == battle.playerTeam ||
                player.visible.Contains(unit.Cell))
            {
                visibility = Visibility.Visible;
            }
            else if (player.detected.Contains(unit.Cell))
            {
                visibility = Visibility.Detected;
            }

            unit.Movement.puppet.SetVision(
                visibility
            );
        }
    }
    private void Subscribe(ChapterScr state)
    {
        if (state == null ||
            !subscribedStates.Add(state))
            return;

        state.OnEffectApplied += HandleEffect;

        state.OnEffectRemoved += HandleEffect;

        state.OnCritical += HandleStateChanged;

        state.OnRecovered += HandleStateChanged;

        state.OnDied += HandleStateChanged;
    }

    private void Unsubscribe(ChapterScr state)
    {
        if (state == null ||
            !subscribedStates.Remove(state))
            return;

        state.OnEffectApplied -= HandleEffect;

        state.OnEffectRemoved -= HandleEffect;

        state.OnCritical -= HandleStateChanged;

        state.OnRecovered -= HandleStateChanged;

        state.OnDied -= HandleStateChanged;
    }

    private void HandleUnitRegistered(
        BattleRegistryScr.UnitData unit)
    {
        Subscribe(unit.State);

        Invalidate();
    }

    private void HandleUnitRemoved(
        BattleRegistryScr.UnitData unit)
    {
        Unsubscribe(unit.State);

        Invalidate();
    }

    private void HandleEffect(Effect effect)
    {
        if (effect == null)
            return;

        if (effect.effectType ==
            EffectType.alternativeVision)
        {
            Invalidate();
        }
    }

    private void HandleStateChanged(ChapterScr state)
    {
        Invalidate();
    }

    private void HandleMapChanged(Vector3Int cell)
    {
        cell.z = 0;

        if (IsMapCell(cell))
        {
            if (mapCells.Add(cell))
                DrawFogCell(cell);
        }
        else
        {
            mapCells.Remove(cell);

            clearFogCells.Remove(cell);

            if (fogmap != null)
                fogmap.SetTile(cell, null);
        }

        Invalidate();
    }

    public void Invalidate()
    {
        dirty = true;
    }

    // ==================================================
    // TEAM CACHE
    // ==================================================

    private TeamVision GetTeamVision(int teamIndex)
    {
        if (!teamVision.TryGetValue(
                teamIndex,
                out TeamVision result))
        {
            result = new TeamVision();

            teamVision.Add(teamIndex, result);
        }

        return result;
    }

    // ==================================================
    // OBSERVATION
    // ==================================================

    public float GetObservationRange(ChapterScr state)
    {
        if (state == null || battle == null)
            return 0f;

        if (state.weapon != null)
        {
            return Mathf.Max(
                0f,
                state.weapon.observationRange
            );
        }

        return Mathf.Max(
            0f,
            battle.rules.observationRange
        );
    }

    private bool CanObserve(
        BattleRegistryScr.UnitData unit)
    {
        return unit != null &&
               unit.IsActive &&
               unit.State != null &&
               !unit.State.IsDead &&
               !unit.State.IsCritical;
    }

    private bool IsMapCell(Vector3Int cell)
    {
        return battle.Map.HasFloor(cell) ||
               battle.Map.IsStaticWall(cell);
    }

    private bool BlocksVision(Vector3Int cell)
    {
        return battle.Map.IsShotBlocked(
            cell,
            false
        );
    }

    // ==================================================
    // LINE OF SIGHT
    // ==================================================

    private bool HasLineOfSight(
        Vector3Int origin,
        Vector3Int target)
    {
        if (origin == target)
            return true;

        int x = origin.x;

        int y = origin.y;

        int dx = Mathf.Abs(target.x - x);

        int dy = Mathf.Abs(target.y - y);

        int sx = target.x > x ? 1 : -1;

        int sy = target.y > y ? 1 : -1;

        int ix = 0;

        int iy = 0;

        while (ix < dx || iy < dy)
        {
            long decision =
                (1L + 2L * ix) * dy -
                (1L + 2L * iy) * dx;

            if (decision == 0)
            {
                Vector3Int sideX =
                    new Vector3Int(x + sx, y, 0);

                Vector3Int sideY =
                    new Vector3Int(x, y + sy, 0);

                if (BlocksVision(sideX) ||
                    BlocksVision(sideY))
                    return false;

                x += sx;
                y += sy;

                ix++;
                iy++;
            }
            else if (decision < 0)
            {
                x += sx;
                ix++;
            }
            else
            {
                y += sy;
                iy++;
            }

            Vector3Int cell =
                new Vector3Int(x, y, 0);

            // The wall itself is visible.
            // Cells behind it are not.

            if (cell == target)
                return true;

            if (BlocksVision(cell))
                return false;
        }

        return true;
    }

    // ==================================================
    // COLLECT VISION
    // ==================================================

    private void CollectVision(
        BattleRegistryScr.UnitData unit,
        TeamVision result)
    {
        Vector3Int origin = unit.Cell;

        origin.z = 0;

        float radius =
            GetObservationRange(unit.State);

        float radiusSquared =
            radius * radius;

        int searchRadius =
            Mathf.CeilToInt(radius);

        bool alternative =
            unit.State.HasEffect(
                EffectType.alternativeVision
            );

        BoundsInt bounds =
            battle.tilemap.cellBounds;

        if (battle.solidmap != null)
        {
            BoundsInt walls =
                battle.solidmap.cellBounds;

            Vector3Int min =
                Vector3Int.Min(bounds.min, walls.min);

            Vector3Int max =
                Vector3Int.Max(bounds.max, walls.max);

            bounds.SetMinMax(min, max);
        }

        int minX = Mathf.Max(
            bounds.xMin,
            origin.x - searchRadius
        );

        int maxX = Mathf.Min(
            bounds.xMax - 1,
            origin.x + searchRadius
        );

        int minY = Mathf.Max(
            bounds.yMin,
            origin.y - searchRadius
        );

        int maxY = Mathf.Min(
            bounds.yMax - 1,
            origin.y + searchRadius
        );

        for (int x = minX; x <= maxX; x++)
        {
            for (int y = minY; y <= maxY; y++)
            {
                Vector3Int cell =
                    new Vector3Int(x, y, 0);

                Vector3Int delta = cell - origin;

                if (delta.sqrMagnitude > radiusSquared)
                    continue;

                if (!IsMapCell(cell))
                    continue;

                if (result.visible.Contains(cell))
                    continue;

                if (alternative)
                {
                    result.detected.Add(cell);

                    continue;
                }

                if (!HasLineOfSight(origin, cell))
                    continue;

                result.visible.Add(cell);

                result.detected.Remove(cell);
            }
        }

        // Own position is always known.

        result.visible.Add(origin);

        result.detected.Remove(origin);
    }

    // ==================================================
    // REFRESH
    // ==================================================

    public bool Refresh()
    {
        if (!initialized ||
            !dirty ||
            refreshing)
            return false;

        refreshing = true;

        dirty = false;

        try
        {
            foreach (TeamVision data in teamVision.Values)
            {
                data.visible.Clear();

                data.detected.Clear();
            }

            foreach (var unit in battle.Registry.Units)
            {
                TeamVision data =
                    GetTeamVision(unit.TeamIndex);

                // Even critical allies remain known.

                if (unit.IsActive)
                {
                    data.visible.Add(unit.Cell);

                    data.detected.Remove(unit.Cell);
                }

                if (!CanObserve(unit))
                    continue;

                CollectVision(unit, data);
            }

            RefreshFog();

            Version++;
        }
        finally
        {
            refreshing = false;
        }

        OnVisionChanged?.Invoke();

        return true;
    }

    // ==================================================
    // PUBLIC API
    // ==================================================

    public Visibility GetVisibility(
        int teamIndex,
        Vector3Int cell)
    {
        if (!initialized)
            return Visibility.Hidden;

        Refresh();

        cell.z = 0;

        TeamVision data =
            GetTeamVision(teamIndex);

        if (data.visible.Contains(cell))
            return Visibility.Visible;

        if (data.detected.Contains(cell))
            return Visibility.Detected;

        return Visibility.Hidden;
    }

    public Visibility GetVisibility(
        ChapterMoveScr observer,
        Vector3Int cell)
    {
        if (observer == null ||
            battle == null)
            return Visibility.Hidden;

        int teamIndex =
            battle.Registry.GetTeamIndex(observer);

        if (teamIndex < 0)
            return Visibility.Hidden;

        return GetVisibility(teamIndex, cell);
    }

    public bool IsVisible(
        ChapterMoveScr observer,
        Vector3Int cell)
    {
        return GetVisibility(observer, cell) ==
               Visibility.Visible;
    }

    public bool CanDetect(
        ChapterMoveScr observer,
        Vector3Int cell)
    {
        return GetVisibility(observer, cell) !=
               Visibility.Hidden;
    }

    public Visibility GetPlayerVisibility(
        Vector3Int cell)
    {
        if (battle == null)
            return Visibility.Hidden;

        return GetVisibility(
            battle.playerTeam,
            cell
        );
    }

    // ==================================================
    // FOG INITIALIZATION
    // ==================================================

    private void InitializeFog()
    {
        mapCells.Clear();

        clearFogCells.Clear();

        CollectMapCells(battle.tilemap);

        CollectMapCells(battle.solidmap);

        if (fogmap == null || fogTile == null)
            return;

        fogmap.ClearAllTiles();

        foreach (Vector3Int cell in mapCells)
        {
            DrawFogCell(cell);
        }
    }

    private void CollectMapCells(Tilemap map)
    {
        if (map == null)
            return;

        foreach (Vector3Int cell in
                 map.cellBounds.allPositionsWithin)
        {
            if (!map.HasTile(cell))
                continue;

            Vector3Int normalized = cell;

            normalized.z = 0;

            mapCells.Add(normalized);
        }
    }

    // ==================================================
    // FOG DRAWING
    // ==================================================

    private void DrawFogCell(Vector3Int cell)
    {
        if (fogmap == null ||
            fogTile == null)
            return;

        fogmap.SetTile(cell, fogTile);

        fogmap.SetTileFlags(
            cell,
            TileFlags.None
        );

        fogmap.SetColor(
            cell,
            new Color(1f, 1f, 1f, fogAlpha)
        );
    }

    private void RefreshFog()
    {
        if (fogmap == null ||
            fogTile == null)
            return;

        TeamVision player =
            GetTeamVision(battle.playerTeam);

        changedCells.Clear();

        // Restore fog only where vision was lost.

        foreach (Vector3Int cell in clearFogCells)
        {
            if (player.visible.Contains(cell))
                continue;

            changedCells.Add(cell);
        }

        foreach (Vector3Int cell in changedCells)
        {
            clearFogCells.Remove(cell);

            if (mapCells.Contains(cell))
                DrawFogCell(cell);
        }

        // Remove fog only from newly visible cells.

        foreach (Vector3Int cell in player.visible)
        {
            if (!mapCells.Contains(cell))
                continue;

            if (!clearFogCells.Add(cell))
                continue;

            fogmap.SetTile(cell, null);
        }
    }

    // ==================================================
    // CLEANUP
    // ==================================================

    public void Dispose()
    {
        if (battle != null)
        {
            battle.Registry.OnUnitRegistered -=
                HandleUnitRegistered;

            battle.Registry.OnUnitRemoved -=
                HandleUnitRemoved;

            battle.Registry.OnRegistryChanged -=
                Invalidate;

            battle.Map.OnCellChanged -=
                HandleMapChanged;
        }

        foreach (ChapterScr state in subscribedStates)
        {
            if (state == null)
                continue;

            state.OnEffectApplied -= HandleEffect;

            state.OnEffectRemoved -= HandleEffect;

            state.OnCritical -= HandleStateChanged;

            state.OnRecovered -= HandleStateChanged;

            state.OnDied -= HandleStateChanged;
        }

        subscribedStates.Clear();

        teamVision.Clear();

        mapCells.Clear();

        clearFogCells.Clear();

        changedCells.Clear();

        initialized = false;

        refreshing = false;

        dirty = true;

        battle = null;

        fogmap = null;

        fogTile = null;
    }
}