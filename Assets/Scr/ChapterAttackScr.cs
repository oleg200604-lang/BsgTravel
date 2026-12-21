using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;
using Random = UnityEngine.Random;

[RequireComponent(typeof(ChapterMoveScr))]
[RequireComponent(typeof(ChapterScr))]
public class ChapterAttackScr : MonoBehaviour
{
    // ==================================================
    // SETTINGS
    // ==================================================

    [Header("Tactical cover")]
    public bool allowPeeking = true;

    [Range(0f, 0.5f)]
    public float peekOffset = 0.5f;

    [Range(0f, 0.49f)]
    public float targetExposureRadius = 0.45f;

    [Range(0f, 2f)]
    public float maxCoverPenalty = 1f;

    [Header("Living cover")]
    [Min(0f)]
    public float chapterCoverPenalty = 0.5f;

    [Min(0f)]
    public float shoulderDistance = 1.5f;

    [Header("Critical damage")]
    [Min(1f)]
    public float criticalMultiplier = 2f;

    [Header("Visualization")]
    [Min(1)]
    public int maxVisualRadius = 20;

    public bool debugAttack = false;

    // ==================================================
    // REFERENCES
    // ==================================================

    private Tilemap tilemap;
    private Tilemap solidmap;

    private BattleManagerScr battle;
    private ChapterMoveScr moveScr;
    private ChapterScr chapterScr;

    // ==================================================
    // STATE
    // ==================================================

    private WeaponData activeWeapon;

    private bool aimingAttack;
    private bool hasPreview;
    private Vector3Int targetCell;

    public bool IsAiming => aimingAttack;
    public bool HasPreview => hasPreview;
    public Vector3Int TargetCell => targetCell;
    public WeaponData ActiveWeapon => activeWeapon;

    public event Action OnFired;

    private readonly HashSet<Vector3Int> drawnCells =
        new HashSet<Vector3Int>();

    private readonly Dictionary<Vector3Int, ChapterMoveScr>
        occupiedCells =
            new Dictionary<Vector3Int, ChapterMoveScr>();

    private readonly HashSet<ChapterMoveScr> allies =
        new HashSet<ChapterMoveScr>();

    private static readonly Vector3Int[] CardinalDirections =
    {
        Vector3Int.right,
        Vector3Int.left,
        Vector3Int.up,
        Vector3Int.down
    };

    // Nine points inside the target cell.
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

    private const float Epsilon = 0.00001f;

    // ==================================================
    // SHOT DATA
    // ==================================================

    private struct ShotHit
    {
        public ChapterScr chapter;
        public float chance;

        public ShotHit(ChapterScr chapter, float chance)
        {
            this.chapter = chapter;
            this.chance = chance;
        }
    }

    private class ShotResult
    {
        public float targetChance;
        public float visibility;

        public Vector2 from;
        public Vector2 to;

        public readonly List<ShotHit> hits =
            new List<ShotHit>();
    }

    // ==================================================
    // INITIALIZATION
    // ==================================================

    public void Initialize(
        Tilemap tilemaps,
        BattleManagerScr manager)
    {
        tilemap = tilemaps;
        battle = manager;
        solidmap = manager.solidmap;

        moveScr = GetComponent<ChapterMoveScr>();
        chapterScr = GetComponent<ChapterScr>();

        if (solidmap == null)
        {
            Debug.LogError(
                "ChapterAttackScr: Solidmap is missing.",
                this
            );
        }
    }

    // ==================================================
    // ATTACK CONTROL
    // ==================================================

    private bool CanAttack()
    {
        return battle != null &&
               tilemap != null &&
               solidmap != null &&
               moveScr != null &&
               chapterScr != null &&
               battle.SelectedChapter == moveScr &&
               battle.CanControlChapter(moveScr) &&
               chapterScr.initiative > 0;
    }

    public void StartAttack(WeaponData weapon = null)
    {
        if (!CanAttack()) return;

        CancelAttack();

        activeWeapon = weapon != null
            ? weapon
            : chapterScr.weapon;

        if (activeWeapon == null)
        {
            battle.CommandCancel();
            return;
        }

        aimingAttack = true;

        Redraw();
    }

    public void CancelAttack()
    {
        aimingAttack = false;
        hasPreview = false;
        activeWeapon = null;

        ClearHighlights();
    }

    public void HandleAttackFinished(Vector3Int target)
    {
        if (!aimingAttack ||
            activeWeapon == null ||
            !CanAttack())
            return;

        target.z = 0;

        RefreshOccupiedCells();

        ShotResult result = IsValidTarget(target)
            ? TraceShot(target)
            : null;

        if (result == null ||
            result.targetChance <= 0f)
        {
            hasPreview = false;
            Redraw();
            return;
        }

        if (hasPreview && targetCell == target)
        {
            Fire(result);
            return;
        }

        targetCell = target;
        hasPreview = true;

        Redraw();
    }

    private bool IsValidTarget(Vector3Int target)
    {
        if (!IsFloor(target))
            return false;

        if (!occupiedCells.TryGetValue(
                target,
                out ChapterMoveScr chapter))
            return false;

        return chapter != null &&
               !IsShoulder(chapter);
    }

    // ==================================================
    // MAP AND CHAPTERS
    // ==================================================

    private bool IsFloor(Vector3Int cell)
    {
        return tilemap.HasTile(cell) &&
               !solidmap.HasTile(cell);
    }

    private void RefreshOccupiedCells()
    {
        occupiedCells.Clear();
        allies.Clear();

        foreach (var team in battle.teams)
        {
            bool alliedTeam =
                team.chapter.Contains(moveScr);

            foreach (var chapter in team.chapter)
            {
                if (chapter == null ||
                    chapter == moveScr ||
                    !chapter.gameObject.activeInHierarchy)
                    continue;

                Vector3Int cell = chapter.CurrentCell;
                cell.z = 0;

                occupiedCells[cell] = chapter;

                if (alliedTeam)
                    allies.Add(chapter);
            }
        }
    }

    private bool IsShoulder(ChapterMoveScr chapter)
    {
        return chapter != null &&
               allies.Contains(chapter) &&
               Vector3Int.Distance(
                   moveScr.CurrentCell,
                   chapter.CurrentCell
               ) <= shoulderDistance;
    }

    // ==================================================
    // WEAPON ACCURACY
    // ==================================================

    private bool IsPenetrating()
    {
        if (activeWeapon == null ||
            activeWeapon.weaponPower == null)
            return false;

        foreach (WeaponPower power in activeWeapon.weaponPower)
        {
            if (power == WeaponPower.penetratingShot)
                return true;
        }

        return false;
    }

    private float CalculateInterference(float distance)
    {
        if (activeWeapon.range == null ||
            activeWeapon.range.Length < 2)
            return 0f;

        float range = distance + 1f;

        float interference = Mathf.Max(
            0f,
            activeWeapon.range[0] - range,
            range - activeWeapon.range[1]
        );

        return interference *
               Mathf.Max(0f, activeWeapon.debuf);
    }

    private float CalculateChance(
        Vector3Int target,
        float livingCover,
        float tacticalCover)
    {
        float distance = Vector3Int.Distance(
            moveScr.CurrentCell,
            target
        );

        float accuracy =
            (chapterScr.state.precision +
             chapterScr.stateBonus.precision +
             activeWeapon.accuracy) / 2f;

        return Mathf.Clamp(
            accuracy -
            CalculateInterference(distance) -
            livingCover -
            tacticalCover,
            0f,
            2f
        );
    }

    // ==================================================
    // GRID GEOMETRY
    // ==================================================

    private Vector2 CellCenter(Vector3Int cell)
    {
        return new Vector2(
            cell.x + 0.5f,
            cell.y + 0.5f
        );
    }

    private Vector3Int PointToCell(Vector2 point)
    {
        return new Vector3Int(
            Mathf.FloorToInt(point.x),
            Mathf.FloorToInt(point.y),
            0
        );
    }

    private Vector3 GridToWorld(Vector2 point)
    {
        return tilemap.CellToLocalInterpolated(
            new Vector3(point.x, point.y, 0f)
        ) is Vector3 local
            ? tilemap.transform.TransformPoint(local)
            : Vector3.zero;
    }

    private bool IsRayBlocked(
        Vector3Int cell,
        bool penetrating)
    {
        if (solidmap.HasTile(cell))
            return !penetrating;

        return !tilemap.HasTile(cell);
    }

    // ==================================================
    // DDA RAY TRAVERSAL
    // ==================================================

    // Traverses exact grid intersections.
    // No ray sampling and no Physics2D dependency.
    private bool TraceRay(
        Vector2 from,
        Vector2 to,
        bool penetrating,
        List<Vector3Int> cells)
    {
        cells.Clear();

        Vector3Int current = PointToCell(from);
        Vector3Int end = PointToCell(to);

        if (IsRayBlocked(current, penetrating))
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
            if (crossX && crossY &&
                Mathf.Abs(tMaxX - tMaxY) <= Epsilon)
            {
                Vector3Int sideX = current +
                    new Vector3Int(stepX, 0, 0);

                Vector3Int sideY = current +
                    new Vector3Int(0, stepY, 0);

                // Do not shoot through closed corners.
                if (IsRayBlocked(sideX, penetrating) ||
                    IsRayBlocked(sideY, penetrating))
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

            if (IsRayBlocked(current, penetrating))
                return false;

            cells.Add(current);
        }

        return current == end;
    }

    // ==================================================
    // PEEK POSITIONS
    // ==================================================

    private List<Vector2> GetPeekPositions(
        Vector3Int origin,
        Vector3Int target,
        bool penetrating)
    {
        Vector2 center = CellCenter(origin);

        List<Vector2> positions =
            new List<Vector2> { center };

        if (!allowPeeking ||
            penetrating ||
            peekOffset <= 0f)
            return positions;

        // Keep the firing point inside its own cell.
        float offset = Mathf.Min(
            peekOffset,
            0.499f
        );

        Vector3Int toTarget = target - origin;

        foreach (Vector3Int direction in CardinalDirections)
        {
            Vector3Int wall = origin + direction;

            if (!solidmap.HasTile(wall))
                continue;

            // Wall must face the target.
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
                Vector3Int peekDirection = side * sign;

                Vector3Int adjacent =
                    origin + peekDirection;

                Vector3Int wallEdge =
                    wall + peekDirection;

                // Only actual wall edges are valid.
                if (!IsFloor(adjacent) ||
                    !IsFloor(wallEdge))
                    continue;

                Vector2 point = center +
                    new Vector2(
                        peekDirection.x,
                        peekDirection.y
                    ) * offset;

                if (!positions.Contains(point))
                    positions.Add(point);
            }
        }

        return positions;
    }

    // ==================================================
    // LIVING COVER
    // ==================================================

    private float CollectLivingCover(
        List<Vector3Int> cells,
        Vector3Int target,
        List<ShotHit> hits)
    {
        float cover = 0f;

        foreach (Vector3Int cell in cells)
        {
            if (cell == target)
                continue;

            if (!occupiedCells.TryGetValue(
                    cell,
                    out ChapterMoveScr chapter))
                continue;

            if (chapter == null ||
                IsShoulder(chapter))
                continue;

            ChapterScr state =
                chapter.GetComponent<ChapterScr>();

            if (state == null)
                continue;

            if (hits != null)
            {
                hits.Add(
                    new ShotHit(
                        state,
                        CalculateChance(cell, cover, 0f)
                    )
                );
            }

            cover += chapterCoverPenalty;
        }

        return cover;
    }

    // ==================================================
    // VISIBILITY AND SHOT SIMULATION
    // ==================================================

    private ShotResult TraceShot(Vector3Int target)
    {
        target.z = 0;

        Vector3Int origin = moveScr.CurrentCell;

        if (activeWeapon == null ||
            target == origin ||
            !IsFloor(target))
            return null;

        occupiedCells.TryGetValue(
            target,
            out ChapterMoveScr targetChapter
        );

        if (IsShoulder(targetChapter))
            return null;

        bool penetrating = IsPenetrating();

        List<Vector2> origins = GetPeekPositions(
            origin,
            target,
            penetrating
        );

        Vector2 targetCenter = CellCenter(target);

        ShotResult bestResult = null;

        List<Vector3Int> rayCells =
            new List<Vector3Int>();

        List<Vector3Int> bestRayCells =
            new List<Vector3Int>();

        float radius = Mathf.Clamp(
            targetExposureRadius,
            0f,
            0.49f
        );

        foreach (Vector2 from in origins)
        {
            int visiblePoints = 0;

            float bestLivingCover =
                float.PositiveInfinity;

            float bestPointDistance =
                float.PositiveInfinity;

            Vector2 bestPoint = targetCenter;

            bestRayCells.Clear();

            // Calculate the visible part of the target.
            foreach (Vector2 offset in ExposurePoints)
            {
                Vector2 to =
                    targetCenter + offset * radius;

                if (!TraceRay(
                        from,
                        to,
                        penetrating,
                        rayCells))
                    continue;

                visiblePoints++;

                float livingCover =
                    CollectLivingCover(
                        rayCells,
                        target,
                        null
                    );

                float pointDistance =
                    (to - targetCenter).sqrMagnitude;

                // Prefer less living cover.
                // With equal cover prefer target center.
                bool betterRay =
                    livingCover < bestLivingCover ||
                    (Mathf.Approximately(
                        livingCover,
                        bestLivingCover
                    ) &&
                    pointDistance < bestPointDistance);

                if (!betterRay)
                    continue;

                bestLivingCover = livingCover;
                bestPointDistance = pointDistance;
                bestPoint = to;

                bestRayCells.Clear();
                bestRayCells.AddRange(rayCells);
            }

            // Completely hidden target.
            if (visiblePoints == 0)
                continue;

            float visibility =
                (float)visiblePoints /
                ExposurePoints.Length;

            float tacticalCover =
                (1f - visibility) *
                maxCoverPenalty;

            float chance = CalculateChance(
                target,
                bestLivingCover,
                tacticalCover
            );

            // Keep the most effective firing position.
            if (bestResult != null &&
                chance <= bestResult.targetChance)
                continue;

            ShotResult result = new ShotResult
            {
                from = from,
                to = bestPoint,
                visibility = visibility,
                targetChance = chance
            };

            // Save actual intermediate targets.
            CollectLivingCover(
                bestRayCells,
                target,
                result.hits
            );

            if (targetChapter != null)
            {
                ChapterScr state =
                    targetChapter.GetComponent<ChapterScr>();

                if (state != null)
                {
                    result.hits.Add(
                        new ShotHit(state, chance)
                    );
                }
            }

            bestResult = result;
        }

        return bestResult;
    }

    // ==================================================
    // PUBLIC API
    // ==================================================

    public float GetHitChance(Vector3Int target)
    {
        if (activeWeapon == null ||
            battle == null)
            return 0f;

        RefreshOccupiedCells();

        ShotResult result = TraceShot(target);

        return result != null
            ? result.targetChance
            : 0f;
    }

    public bool IsTargetAvailable(Vector3Int target)
    {
        if (activeWeapon == null ||
            battle == null)
            return false;

        target.z = 0;

        RefreshOccupiedCells();

        if (!IsValidTarget(target))
            return false;

        ShotResult result = TraceShot(target);

        return result != null &&
               result.targetChance > 0f;
    }

    // Useful for future UI and AI.
    public float GetVisibility(Vector3Int target)
    {
        if (activeWeapon == null ||
            battle == null)
            return 0f;

        RefreshOccupiedCells();

        ShotResult result = TraceShot(target);

        return result != null
            ? result.visibility
            : 0f;
    }

    // ==================================================
    // FIRE AND DAMAGE
    // ==================================================

    private void Fire(ShotResult result)
    {
        if (!CanAttack() ||
            activeWeapon == null ||
            result == null ||
            result.targetChance <= 0f)
            return;

        int baseDamage = activeWeapon.damage;

        if (debugAttack)
        {
            Debug.DrawLine(
                GridToWorld(result.from),
                GridToWorld(result.to),
                Color.red,
                3f
            );

            Debug.Log(
                $"Visibility: {result.visibility:P0} | " +
                $"Accuracy: {result.targetChance:P0}"
            );
        }

        OnFired?.Invoke();

        foreach (ShotHit hit in result.hits)
        {
            ResolveHit(hit, baseDamage);
        }

        FinishAttack();
    }

    private void ResolveHit(
        ShotHit hit,
        int baseDamage)
    {
        if (hit.chapter == null ||
            hit.chance <= 0f)
            return;

        float roll = Random.value;

        bool critical =
            hit.chance >= 2f ||
            roll < hit.chance - 1f;

        bool successful =
            hit.chance >= 1f ||
            roll < hit.chance;

        if (!successful)
        {
            if (debugAttack)
                Debug.Log($"MISS: {hit.chapter.name}");

            return;
        }

        int damage = critical
            ? Mathf.RoundToInt(
                baseDamage * criticalMultiplier
            )
            : baseDamage;

        hit.chapter.TakeDamage(damage);

        if (debugAttack)
        {
            string type = critical
                ? "CRITICAL"
                : "HIT";

            Debug.Log(
                $"{type}: {hit.chapter.name} | " +
                $"Damage: {damage}"
            );
        }
    }

    private void FinishAttack()
    {
        chapterScr.initiative = Mathf.Max(
            0,
            chapterScr.initiative - 1
        );

        chapterScr.TickEffects(EffectTime.onAttack);
        chapterScr.ApplyEffect();

        CancelAttack();

        battle.FinishAction();
    }

    // ==================================================
    // VISUALIZATION
    // ==================================================

    private Color GetChanceColor(float chance)
    {
        return Color.HSVToRGB(
            Mathf.Clamp(chance, 0f, 2f) / 3f,
            1f,
            1f
        );
    }

    private void SetHighlight(
        Vector3Int cell,
        Tile tile,
        Color color)
    {
        if (tile == null)
            return;

        battle.highlightmap.SetTile(cell, tile);

        battle.highlightmap.SetTileFlags(
            cell,
            TileFlags.None
        );

        battle.highlightmap.SetColor(cell, color);

        drawnCells.Add(cell);
    }

    private void ClearHighlights()
    {
        if (battle != null &&
            battle.highlightmap != null)
        {
            foreach (Vector3Int cell in drawnCells)
            {
                battle.highlightmap.SetTileFlags(
                    cell,
                    TileFlags.None
                );

                battle.highlightmap.SetColor(
                    cell,
                    Color.white
                );

                battle.highlightmap.SetTile(cell, null);
            }
        }

        drawnCells.Clear();
    }

    private void DrawAttackCell(Vector3Int cell)
    {
        if (!IsFloor(cell) ||
            cell == moveScr.CurrentCell)
            return;

        ShotResult result = TraceShot(cell);

        if (result == null ||
            result.targetChance <= 0f)
            return;

        int tileIndex = 4;

        if (occupiedCells.ContainsKey(cell))
            tileIndex = 3;

        if (hasPreview && targetCell == cell)
            tileIndex = 0;

        SetHighlight(
            cell,
            battle.tiles[tileIndex],
            GetChanceColor(result.targetChance)
        );
    }

    private void Redraw()
    {
        ClearHighlights();

        if (!aimingAttack ||
            activeWeapon == null ||
            battle.highlightmap == null ||
            battle.tiles == null ||
            battle.tiles.Length < 5)
            return;

        RefreshOccupiedCells();

        Vector3Int origin = moveScr.CurrentCell;

        for (int x = -maxVisualRadius;
             x <= maxVisualRadius;
             x++)
        {
            for (int y = -maxVisualRadius;
                 y <= maxVisualRadius;
                 y++)
            {
                DrawAttackCell(
                    origin + new Vector3Int(x, y, 0)
                );
            }
        }

        // Preserve highlighting of distant units.
        foreach (var pair in occupiedCells)
        {
            Vector3Int offset = pair.Key - origin;

            if (Mathf.Abs(offset.x) <= maxVisualRadius &&
                Mathf.Abs(offset.y) <= maxVisualRadius)
                continue;

            DrawAttackCell(pair.Key);
        }
    }
}