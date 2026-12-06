using System;
using UnityEngine;
using UnityEngine.Tilemaps;
using System.Collections.Generic;

public class ChapterMoveScr : MonoBehaviour
{
    private Tilemap tilemap;
    private Tilemap solidmap;
    private Tilemap highlightmap;
    private Tile[] tiles; // 0 - ціль, 1 - зона руху, 2 - шлях
    private BattleManagerScr battle;
    public TeamScr team;
    private ChapterScr chaperScr;
    public bool isSelected { get; private set; }
    public bool IsMoving => isMoving;
    public Vector3Int CurrentCell => currentCell;
    public event Action<ChapterMoveScr> OnMoveFinished;

    public float moveSpeed = 5f;

    // вартість кроку
    public float straightCost = 1f;   // по одній осі
    public float diagonalCost = 1.5f; // по двох осях

    public bool allowCornerCutting = false; // чи можна йти по діагоналі між двома стінами
    public bool limitByDistance = true;     // обмежити рух за maxMoveDistance
    private Vector3Int currentCell;
    private Vector3Int targetCell;
    private bool aiming = false;      // обрана дія "Хід", вибираємо клітинку
    private bool hasPreview = false;  // перший клік зроблено, шлях показано
    private bool isMoving = false;
    private int pathIndex = 0;

    private List<Vector3Int> path = new List<Vector3Int>();
    private List<Vector3Int> drawnCells = new List<Vector3Int>();
    private Dictionary<Vector3Int, float> costs = new Dictionary<Vector3Int, float>();
    private Dictionary<Vector3Int, Vector3Int> cameFrom = new Dictionary<Vector3Int, Vector3Int>();

    // 8 напрямків: спочатку прямі, потім діагональні
    private readonly Vector3Int[] directions =
    {
        new Vector3Int(1, 0, 0), new Vector3Int(-1, 0, 0),
        new Vector3Int(0, 1, 0), new Vector3Int(0, -1, 0),
        new Vector3Int(1, 1, 0), new Vector3Int(1, -1, 0),
        new Vector3Int(-1, 1, 0), new Vector3Int(-1, -1, 0)
    };

    public void Initialize(Tilemap tilemaps, Tilemap solidmaps, Tilemap highlightmaps, Tile[] tileset, BattleManagerScr manager)
    {
        tilemap = tilemaps;
        solidmap = solidmaps;
        highlightmap = highlightmaps;
        tiles = tileset;
        battle = manager;
    }

    void Start()
    {
        currentCell = tilemap.WorldToCell(transform.position);
        currentCell.z = 0;
        transform.position = tilemap.GetCellCenterWorld(currentCell);
        chaperScr = gameObject.GetComponent<ChapterScr>();
    }

    void Update()
    {
        MoveUpdate();
    }

    // ================= Керування зі сторони менеджера =================

    public void Select()
    {
        isSelected = true;
    }

    public void Deselect()
    {
        isSelected = false;
        CancelMove();
    }

    // дія "Хід" обрана: показуємо зону руху
    public void StartMove()
    {
        if (isMoving) return;
        aiming = true;
        hasPreview = false;
        path.Clear();

        Search(limitByDistance ? chaperScr.state.speed + chaperScr.stateBonus.speed : float.MaxValue);
        Redraw();
    }

    // скасувати вибір цілі / дії
    public void CancelMove()
    {
        if (isMoving) return;
        aiming = false;
        hasPreview = false;
        path.Clear();
        ClearHighlights();
    }

    // 1-й клік по клітинці: показати шлях; 2-й клік по тій же клітинці: піти
    public void HandleCellClick(Vector3Int cell)
    {
        if (!aiming || isMoving && chaperScr.initiative > 0) return;
        cell.z = 0;

        // клітинка недосяжна (стіна, зайнята, поза картою, задалеко) або це ми самі
        if (cell == currentCell || !costs.ContainsKey(cell))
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

        // перший клік (або вибрана інша цільова клітинка)
        targetCell = cell;
        BuildPath();
        hasPreview = true;
        chaperScr.initiative--;
        Redraw();
    }

    // ================= Рух =================

    private void ConfirmMove()
    {
        if (path.Count == 0) return;

        aiming = false;
        hasPreview = false;
        isMoving = true;
        pathIndex = 0;

        // під час руху лишаємо підсвіченою тільки фінальну точку
        ClearHighlights();
        SetHighlight(targetCell, tiles[0]);
        battle.CommandCancel();
    }

    private void MoveUpdate()
    {
        if (!isMoving) return;

        Vector3 pointWorld = tilemap.GetCellCenterWorld(path[pathIndex]);
        transform.position = Vector3.MoveTowards(transform.position, pointWorld, moveSpeed * Time.deltaTime);

        if (Vector3.Distance(transform.position, pointWorld) < 0.001f)
        {
            transform.position = pointWorld;
            currentCell = path[pathIndex]; // тепер ми реально в цій клітинці
            pathIndex++;

            if (pathIndex >= path.Count)
            {
                isMoving = false;
                path.Clear();
                ClearHighlights();
                isSelected = false;
                OnMoveFinished?.Invoke(this);
            }
        }
    }

    private bool IsTerrainWalkable(Vector3Int cell)
    {
        return tilemap.HasTile(cell) && !solidmap.HasTile(cell);
    }

    private bool IsWalkable(Vector3Int cell)
    {
        return IsTerrainWalkable(cell) && !battle.IsCellOccupied(cell, this);
    }

    private bool CanStep(Vector3Int from, Vector3Int to)
    {
        if (!IsWalkable(to)) return false;

        Vector3Int d = to - from;
        if (!allowCornerCutting && d.x != 0 && d.y != 0)
        {
            if (!IsTerrainWalkable(from + new Vector3Int(d.x, 0, 0)) || !IsTerrainWalkable(from + new Vector3Int(0, d.y, 0)))
                return false;
        }
        return true;
    }

    private float StepCost(Vector3Int dir)
    {
        return (dir.x != 0 && dir.y != 0) ? diagonalCost : straightCost;
    }

    // Dijkstra від currentCell. Заповнює costs (досяжні клітинки) та cameFrom.
    private void Search(float maxCost)
    {
        costs.Clear();
        cameFrom.Clear();

        List<Vector3Int> open = new List<Vector3Int>();
        HashSet<Vector3Int> closed = new HashSet<Vector3Int>();

        costs[currentCell] = 0f;
        cameFrom[currentCell] = currentCell;
        open.Add(currentCell);

        while (open.Count > 0)
        {
            int best = 0;
            for (int i = 1; i < open.Count; i++)
                if (costs[open[i]] < costs[open[best]]) best = i;

            Vector3Int current = open[best];
            open.RemoveAt(best);

            if (!closed.Add(current)) continue;

            for (int i = 0; i < directions.Length; i++)
            {
                Vector3Int neighbor = current + directions[i];

                if (closed.Contains(neighbor) || !CanStep(current, neighbor))
                    continue;

                float newCost = costs[current] + StepCost(directions[i]);
                if (newCost > maxCost + 0.001f) continue;

                if (!costs.ContainsKey(neighbor) || newCost < costs[neighbor])
                {
                    costs[neighbor] = newCost;
                    cameFrom[neighbor] = current;
                    open.Add(neighbor);
                }
            }
        }
    }

    // шлях до targetCell з уже порахованого cameFrom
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

    // ================= Підсвітка =================

    private void SetHighlight(Vector3Int cell, Tile tile)
    {
        highlightmap.SetTile(cell, tile);
        drawnCells.Add(cell);
    }

    private void ClearHighlights()
    {
        for (int i = 0; i < drawnCells.Count; i++)
            highlightmap.SetTile(drawnCells[i], null);
        drawnCells.Clear();
    }

    // порядок: зона руху -> шлях -> фінальна точка (кожен шар перекриває попередній)
    private void Redraw()
    {
        ClearHighlights();
        if (!aiming || tiles == null || tiles.Length < 3) return;

        foreach (var cell in costs.Keys)
        {
            if (cell == currentCell) continue;
            SetHighlight(cell, tiles[1]);
        }

        if (hasPreview)
        {
            for (int i = 0; i < path.Count - 1; i++)
                SetHighlight(path[i], tiles[2]);

            SetHighlight(targetCell, tiles[0]);
        }
    }
}