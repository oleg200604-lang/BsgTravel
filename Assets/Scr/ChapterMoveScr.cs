using System;
using UnityEngine;
using UnityEngine.Tilemaps;
using System.Collections.Generic;

public class ChapterMoveScr : MonoBehaviour
{
    private BattleRulesScr Rules => battle != null ? battle.Rules : BattleRulesScr.Default;

    public PuppetScr puppet;

    private Tilemap tilemap;
    private Tilemap solidmap;
    private Tilemap highlightmap;

    private Tile[] tiles;
    private BattleManagerScr battle;
    private ChapterScr chaperScr;

    public TeamScr team;

    public bool isSelected { get; private set; }

    public bool IsMoving => isMoving;
    public Vector3Int CurrentCell => currentCell;

    public event Action<ChapterMoveScr> OnMoveFinished;

    public event Action<ChapterMoveScr, Vector3Int>
        OnCellEntered;

    public float moveSpeed => Rules.moveSpeed;

    public float straightCost => Rules.straightCost;
    public float diagonalCost => Rules.diagonalCost;

    public bool allowCornerCutting => Rules.allowCornerCutting;
    public bool limitByDistance => Rules.limitByDistance;

    private Vector3Int currentCell;
    private Vector3Int targetCell;

    private bool aiming;
    private bool hasPreview;
    private bool isMoving;

    private int pathIndex;

    private readonly List<Vector3Int> path =
        new List<Vector3Int>();

    private readonly List<Vector3Int> drawnCells =
        new List<Vector3Int>();

    private readonly Dictionary<Vector3Int, float> costs =
        new Dictionary<Vector3Int, float>();

    private readonly Dictionary<Vector3Int, Vector3Int>
        cameFrom =
            new Dictionary<Vector3Int, Vector3Int>();

    private readonly Vector3Int[] directions =
    {
        new Vector3Int(1, 0, 0),
        new Vector3Int(-1, 0, 0),
        new Vector3Int(0, 1, 0),
        new Vector3Int(0, -1, 0),

        new Vector3Int(1, 1, 0),
        new Vector3Int(1, -1, 0),
        new Vector3Int(-1, 1, 0),
        new Vector3Int(-1, -1, 0)
    };

    // ==================================================
    // INITIALIZATION
    // ==================================================

    public void Initialize(Tilemap tilemaps, Tilemap solidmaps, Tilemap highlightmaps, Tile[] tileset, BattleManagerScr manager)
    {
        tilemap = tilemaps;
        solidmap = solidmaps;
        highlightmap = highlightmaps;

        tiles = tileset;
        battle = manager;

        chaperScr = GetComponent<ChapterScr>();

        currentCell = tilemap.WorldToCell(
            transform.position
        );

        currentCell.z = 0;

        transform.position =
            tilemap.GetCellCenterWorld(currentCell);

        if (puppet != null)
        {
            puppet.SetAiming(false);
            puppet.SetMoving(false);
        }
    }

    private void Update()
    {
        MoveUpdate();
    }

    // ==================================================
    // SELECTION
    // ==================================================

    public void Select()
    {
        isSelected = true;
    }

    public void Deselect()
    {
        isSelected = false;

        CancelMove();
    }

    // ==================================================
    // MOVEMENT CONTROL
    // ==================================================

    public void StartMove()
    {
        if (isMoving ||
            chaperScr == null ||
            !chaperScr.CanAct ||
            chaperScr.initiative <= 0)
            return;

        aiming = true;
        hasPreview = false;

        path.Clear();

        float maxDistance = limitByDistance
            ? Mathf.Max(
                0f,
                chaperScr.state.speed +
                chaperScr.stateBonus.speed
            )
            : float.MaxValue;

        Search(maxDistance);

        Redraw();
    }

    public void CancelMove()
    {
        if (isMoving)
            return;

        aiming = false;
        hasPreview = false;

        path.Clear();

        ClearHighlights();
    }

    public void HandleCellClick(Vector3Int cell)
    {
        if (!aiming || isMoving)
            return;

        cell.z = 0;

        if (cell == currentCell ||
            !costs.ContainsKey(cell))
        {
            hasPreview = false;

            path.Clear();

            Redraw();

            return;
        }

        if (hasPreview && cell == targetCell)
        {
            ConfirmMove();

            return;
        }

        targetCell = cell;

        BuildPath();

        hasPreview = true;

        Redraw();
    }

    // ==================================================
    // MOVEMENT EXECUTION
    // ==================================================

    private void ConfirmMove()
    {
        if (path.Count == 0 ||
            !chaperScr.CanAct ||
            !chaperScr.SpendInitiative())
            return;

        aiming = false;
        hasPreview = false;

        isMoving = true;
        pathIndex = 0;

        ClearHighlights();

        SetHighlight(targetCell, tiles[0]);

        battle.CommandCancel();

        UpdatePuppetMovement();
    }
    private void UpdatePuppetMovement()
    {
        if (!puppet)
            puppet = GetComponentInChildren<PuppetScr>(true);

        if (!puppet)
            return;

        if (!isMoving || pathIndex >= path.Count)
        {
            puppet.SetMoving(false);
            return;
        }

        Vector3 nextPoint =
            tilemap.GetCellCenterWorld(path[pathIndex]);

        Vector2 direction =
            nextPoint - transform.position;

        puppet.SetAiming(false);

        if (direction.sqrMagnitude > 0.000001f)
        {
            puppet.SetMoveDirection(direction);
        }

        puppet.SetMoving(true);
    }
    private bool CanContinueMovement()
    {
        return !battle.battleOver &&
               !chaperScr.IsDead &&
               !chaperScr.IsCritical &&
               !chaperScr.isStan;
    }

    private void MoveUpdate()
    {
        if (!isMoving)
            return;

        if (!CanContinueMovement())
        {
            StopMovement();
            return;
        }

        if (pathIndex >= path.Count)
        {
            FinishMovement();
            return;
        }

        Vector3Int nextCell = path[pathIndex];

        if (!CanStep(currentCell, nextCell))
        {
            StopMovement();
            return;
        }

        Vector3 pointWorld =
            tilemap.GetCellCenterWorld(nextCell);

        UpdatePuppetMovement();

        transform.position = Vector3.MoveTowards(
            transform.position,
            pointWorld,
            moveSpeed * Time.deltaTime
        );

        if (Vector3.Distance(
                transform.position,
                pointWorld) >= 0.001f)
            return;

        transform.position = pointWorld;

        currentCell = nextCell;
        pathIndex++;

        OnCellEntered?.Invoke(this, currentCell);

        if (!isMoving)
            return;

        ChapterReactionScr.NotifyCellEntered(
            battle,
            this
        );

        if (!isMoving)
            return;

        if (!CanContinueMovement())
        {
            StopMovement();
            return;
        }

        if (pathIndex >= path.Count)
            FinishMovement();
    }

    private void FinishMovement()
    {
        if (!isMoving)
            return;

        isMoving = false;

        UpdatePuppetMovement();

        pathIndex = 0;

        path.Clear();

        ClearHighlights();

        if (!chaperScr.IsDead)
        {
            chaperScr.TickEffects(
                EffectTime.onMove
            );
        }

        OnMoveFinished?.Invoke(this);

        ChapterReactionScr.RefreshAllZones(battle);
    }
    public void StopMovement()
    {
        bool wasMoving = isMoving;

        isMoving = false;
        aiming = false;
        hasPreview = false;

        if (wasMoving)
            UpdatePuppetMovement();

        pathIndex = 0;

        path.Clear();

        if (tilemap != null)
        {
            transform.position =
                tilemap.GetCellCenterWorld(currentCell);
        }

        ClearHighlights();

        if (wasMoving)
        {
            if (!chaperScr.IsDead)
            {
                chaperScr.TickEffects(
                    EffectTime.onMove
                );
            }

            OnMoveFinished?.Invoke(this);
        }

        ChapterReactionScr.RefreshAllZones(battle);
    }

    // ==================================================
    // TERRAIN
    // ==================================================

    private bool IsTerrainWalkable(Vector3Int cell)
    {
        return tilemap.HasTile(cell) &&
               !solidmap.HasTile(cell);
    }

    private bool IsWalkable(Vector3Int cell)
    {
        return IsTerrainWalkable(cell) &&
               !battle.IsCellOccupied(cell, this);
    }

    private bool CanStep(
        Vector3Int from,
        Vector3Int to)
    {
        if (!IsWalkable(to))
            return false;

        Vector3Int delta = to - from;

        if (!allowCornerCutting &&
            delta.x != 0 &&
            delta.y != 0)
        {
            Vector3Int sideX = from +
                new Vector3Int(delta.x, 0, 0);

            Vector3Int sideY = from +
                new Vector3Int(0, delta.y, 0);

            if (!IsTerrainWalkable(sideX) ||
                !IsTerrainWalkable(sideY))
                return false;
        }

        return true;
    }

    private float StepCost(Vector3Int direction)
    {
        return Mathf.Max(
            0.001f,
            direction.x != 0 &&
            direction.y != 0
                ? diagonalCost
                : straightCost
        );
    }

    // ==================================================
    // DIJKSTRA
    // ==================================================

    private void Search(float maxCost)
    {
        costs.Clear();
        cameFrom.Clear();

        List<Vector3Int> open =
            new List<Vector3Int>();

        HashSet<Vector3Int> closed =
            new HashSet<Vector3Int>();

        costs[currentCell] = 0f;
        cameFrom[currentCell] = currentCell;

        open.Add(currentCell);

        while (open.Count > 0)
        {
            int best = 0;

            for (int i = 1; i < open.Count; i++)
            {
                if (costs[open[i]] <
                    costs[open[best]])
                {
                    best = i;
                }
            }

            Vector3Int current = open[best];

            open.RemoveAt(best);

            if (!closed.Add(current))
                continue;

            foreach (Vector3Int direction in directions)
            {
                Vector3Int neighbor =
                    current + direction;

                if (closed.Contains(neighbor) ||
                    !CanStep(current, neighbor))
                    continue;

                float newCost =
                    costs[current] +
                    StepCost(direction);

                if (newCost > maxCost + 0.001f)
                    continue;

                if (!costs.ContainsKey(neighbor) ||
                    newCost < costs[neighbor])
                {
                    costs[neighbor] = newCost;
                    cameFrom[neighbor] = current;

                    open.Add(neighbor);
                }
            }
        }
    }

    private void BuildPath()
    {
        path.Clear();

        Vector3Int step = targetCell;

        while (step != currentCell)
        {
            path.Add(step);

            step = cameFrom[step];
        }

        path.Reverse();
    }

    // ==================================================
    // VISUALIZATION
    // ==================================================

    private void SetHighlight(
        Vector3Int cell,
        Tile tile)
    {
        if (highlightmap == null || tile == null)
            return;

        highlightmap.SetTile(cell, tile);

        highlightmap.SetTileFlags(
            cell,
            TileFlags.None
        );

        highlightmap.SetColor(
            cell,
            Color.white
        );

        drawnCells.Add(cell);
    }

    private void ClearHighlights()
    {
        if (highlightmap != null)
        {
            foreach (Vector3Int cell in drawnCells)
            {
                highlightmap.SetTile(cell, null);
            }
        }

        drawnCells.Clear();
    }

    private void Redraw()
    {
        ClearHighlights();

        if (!aiming ||
            tiles == null ||
            tiles.Length < 3)
            return;

        foreach (Vector3Int cell in costs.Keys)
        {
            if (cell != currentCell)
                SetHighlight(cell, tiles[1]);
        }

        if (!hasPreview)
            return;

        for (int i = 0; i < path.Count - 1; i++)
        {
            SetHighlight(path[i], tiles[2]);
        }

        SetHighlight(targetCell, tiles[0]);
    }
}