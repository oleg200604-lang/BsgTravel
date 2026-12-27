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
    public PuppetScr puppet;
    [Header("Visualization")]
    [Min(1)]
    private int maxVisualRadius => battle.rules.maxVisualRadius;


    private bool debugAttack =>
        battle.rules.debugAttack;

    private readonly Dictionary<Vector3Int, float>
    attackAreaBuffer =
        new Dictionary<Vector3Int, float>();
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
    private bool isFiring;

    private Vector3Int targetCell;

    public bool IsAiming => aimingAttack;
    public bool HasPreview => hasPreview;
    public bool IsFiring => isFiring;

    public Vector3Int TargetCell => targetCell;
    public WeaponData ActiveWeapon => activeWeapon;

    // ==================================================
    // EVENTS
    // ==================================================

    public event Action OnFired;

    // ==================================================
    // CACHE
    // ==================================================

    private readonly HashSet<Vector3Int> drawnCells =
        new HashSet<Vector3Int>();

    private readonly Dictionary<Vector3Int, ChapterMoveScr>
        occupiedCells =
            new Dictionary<Vector3Int, ChapterMoveScr>();

    private readonly HashSet<ChapterMoveScr> allies =
        new HashSet<ChapterMoveScr>();

    private readonly List<Vector3Int> availableProvocateurs =
        new List<Vector3Int>();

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

    private const float Epsilon = 0.00001f;

    // ==================================================
    // SHOT DATA
    // ==================================================

    private struct ShotHit
    {
        public ChapterScr chapter;
        public float chance;

        public ShotHit(
            ChapterScr chapter,
            float chance)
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
    public float GetObservationRange(
    WeaponData weapon)
    {
        if (battle == null ||
            battle.rules == null ||
            weapon == null)
            return 0f;

        float radius = Mathf.Max(
            0f,
            maxVisualRadius
        );

        if (weapon.maximumRange > 0f)
        {
            radius = Mathf.Min(
                radius,
                weapon.maximumRange
            );
        }

        return radius;
    }
    public void Initialize(Tilemap tilemaps, BattleManagerScr manager)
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
    // ATTACK VALIDATION
    // ==================================================

    private bool IsInitialized()
    {
        return battle != null &&
               tilemap != null &&
               solidmap != null &&
               moveScr != null &&
               chapterScr != null;
    }

    private bool CanAttack(WeaponData weapon)
    {
        if (!IsInitialized() ||
            weapon == null ||
            isFiring ||
            battle.battleOver)
            return false;

        if (moveScr.IsMoving ||
            !chapterScr.CanAct)
            return false;

        if (battle.SelectedChapter != moveScr ||
            !battle.CanControlChapter(moveScr))
            return false;

        return chapterScr.initiative >=
               Mathf.Max(1, weapon.actionCost);
    }

    // ==================================================
    // ATTACK CONTROL
    // ==================================================

    public void StartAttack(WeaponData weapon = null)
    {
        if (!IsInitialized() || isFiring)
            return;

        WeaponData selectedWeapon = weapon != null
            ? weapon
            : chapterScr.weapon;

        CancelAttack();

        if (!CanAttack(selectedWeapon))
        {
            battle.CommandCancel();
            return;
        }

        activeWeapon = selectedWeapon;

        aimingAttack = true;
        hasPreview = false;

        Redraw();
    }

    public void CancelAttack()
    {
        bool wasAiming = aimingAttack || hasPreview;

        aimingAttack = false;
        hasPreview = false;

        activeWeapon = null;

        availableProvocateurs.Clear();

        if (puppet != null && wasAiming)
        {
            puppet.SetAiming(false);

            if (moveScr == null || !moveScr.IsMoving)
            {
                puppet.SetMoving(false);
                puppet.UseAutomaticMovement();
            }
        }

        ClearHighlights();
    }

    public void HandleAttackFinished(Vector3Int target)
    {
        if (!aimingAttack ||
            !CanAttack(activeWeapon))
            return;

        target.z = 0;

        RefreshOccupiedCells();

        RefreshProvocateurs(activeWeapon);

        ShotResult result = IsValidTarget(target)
            ? TraceShot(target, activeWeapon)
            : null;

        if (result == null ||
            result.targetChance <= 0f)
        {
            hasPreview = false;

            if (puppet != null)
                puppet.SetAiming(false);

            Redraw();

            return;
        }

        // Second click confirms the attack.
        if (hasPreview && targetCell == target)
        {
            Fire(target, result);

            return;
        }

        targetCell = target;
        hasPreview = true;

        // Puppet aiming integration.
        if (puppet != null)
        {
            Vector3 worldTarget =
                tilemap.GetCellCenterWorld(targetCell);

            puppet.SetMoving(false);
            puppet.SetAimTarget((Vector2)worldTarget);
            puppet.SetAiming(true);
        }

        Redraw();
    }

    // ==================================================
    // MAP
    // ==================================================

    private bool IsFloor(Vector3Int cell)
    {
        return tilemap.HasTile(cell) &&
               !solidmap.HasTile(cell);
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
    // CHAPTER CACHE
    // ==================================================

    private void RefreshOccupiedCells()
    {
        occupiedCells.Clear();
        allies.Clear();

        foreach (TeamScr team in battle.teams)
        {
            if (team == null)
                continue;

            bool alliedTeam =
                team.chapter.Contains(moveScr);

            foreach (ChapterMoveScr chapter in team.chapter)
            {
                if (chapter == null ||
                    chapter == moveScr ||
                    !chapter.gameObject.activeInHierarchy)
                    continue;

                ChapterScr state =
                    chapter.GetComponent<ChapterScr>();

                if (state == null || state.IsDead)
                    continue;

                Vector3Int cell = chapter.CurrentCell;
                cell.z = 0;

                occupiedCells[cell] = chapter;

                if (alliedTeam)
                    allies.Add(chapter);
            }
        }
    }

    private bool IsShoulder(
        ChapterMoveScr chapter,
        WeaponData weapon)
    {
        if (chapter == null ||
            weapon == null ||
            !allies.Contains(chapter))
            return false;

        return Vector3Int.Distance(
            moveScr.CurrentCell,
            chapter.CurrentCell
        ) <= weapon.cover.shoulderDistance;
    }

    private bool IsBasicTarget(
        Vector3Int target,
        WeaponData weapon)
    {
        if (!IsFloor(target) ||
            target == moveScr.CurrentCell)
            return false;

        if (!occupiedCells.TryGetValue(
                target,
                out ChapterMoveScr chapter))
            return false;

        if (chapter == null ||
            IsShoulder(chapter, weapon))
            return false;

        ChapterScr state =
            chapter.GetComponent<ChapterScr>();

        return state != null &&
               !state.IsDead;
    }

    // ==================================================
    // PROVOCATION
    // ==================================================

    private void RefreshProvocateurs(WeaponData weapon)
    {
        availableProvocateurs.Clear();

        if (!chapterScr.IsProvoked ||
            weapon == null)
            return;

        foreach (var pair in occupiedCells)
        {
            ChapterMoveScr chapter = pair.Value;

            if (chapter == null ||
                allies.Contains(chapter))
                continue;

            ChapterScr state =
                chapter.GetComponent<ChapterScr>();

            if (state == null ||
                state.IsDead ||
                state.IsCritical ||
                !state.IsProvocateur)
                continue;

            ShotResult result =
                TraceShot(pair.Key, weapon);

            if (result == null ||
                result.targetChance <= 0f)
                continue;

            availableProvocateurs.Add(pair.Key);
        }
    }

    private bool IsValidTarget(Vector3Int target)
    {
        if (!IsBasicTarget(target, activeWeapon))
            return false;

        if (!chapterScr.IsProvoked ||
            availableProvocateurs.Count == 0)
            return true;

        return availableProvocateurs.Contains(target);
    }

    // ==================================================
    // WEAPON ACCURACY
    // ==================================================

    private bool IsPenetrating(WeaponData weapon)
    {
        return weapon != null &&
               weapon.HasPower(
                   WeaponPower.penetratingShot
               );
    }

    private bool IsWithinRange(
     Vector3Int target,
     WeaponData weapon)
    {
        if (weapon == null)
            return false;

        Vector3Int delta =
            target - moveScr.CurrentCell;

        delta.z = 0;

        float radius =
            GetObservationRange(weapon);

        return delta.sqrMagnitude <=
               radius * radius;
    }

    private bool CanCritical(WeaponData weapon)
    {
        if (!weapon.critical.enabled)
            return false;

        if (weapon.IsElectromagnetic)
            return weapon.electromagnetic.allowCritical;

        return true;
    }

    private float CalculateInterference(
    float distance,
    WeaponData weapon)
    {
        return Mathf.Max(
            0f,
            weapon.GetRangePenalty(distance)
        );
    }
    public void FillAttackArea(
    WeaponData weapon,
    Dictionary<Vector3Int, float> result,
    bool reactionMode = false,
    System.Predicate<Vector3Int> cellFilter = null)
    {
        if (result == null)
            return;

        result.Clear();

        if (!IsInitialized() ||
            battle.rules == null ||
            battle.battleOver ||
            weapon == null ||
            chapterScr.IsDead ||
            chapterScr.IsCritical ||
            chapterScr.isStan)
            return;

        if (reactionMode &&
            (weapon.reaction == null ||
             !weapon.reaction.enabled))
            return;

        // Prepare combat data only once.

        RefreshOccupiedCells();
        RefreshProvocateurs(weapon);

        Vector3Int origin =
            moveScr.CurrentCell;

        float radius =
            GetObservationRange(weapon);

        float radiusSquared =
            radius * radius;

        int searchRadius =
            Mathf.CeilToInt(radius);

        BoundsInt bounds =
            tilemap.cellBounds;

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

                if (cell == origin)
                    continue;

                Vector3Int delta =
                    cell - origin;

                delta.z = 0;

                if (delta.sqrMagnitude >
                    radiusSquared)
                    continue;

                // Reaction sector or another filter.

                if (cellFilter != null &&
                    !cellFilter(cell))
                    continue;

                if (!IsFloor(cell))
                    continue;

                // Provocation restricts actual targets,
                // not visualization of empty cells.

                if (occupiedCells.ContainsKey(cell) &&
                    availableProvocateurs.Count > 0 &&
                    !availableProvocateurs.Contains(cell))
                    continue;

                ShotResult shot =
                    TraceShot(cell, weapon);

                if (shot == null)
                    continue;

                float chance =
                    shot.targetChance;

                if (reactionMode)
                {
                    chance = ModifyReactionChance(
                        chance,
                        weapon
                    );
                }

                if (chance <= 0f)
                    continue;

                result[cell] = chance;
            }
        }
    }
    private float CalculateChance(
        Vector3Int target,
        float livingCover,
        float tacticalCover,
        WeaponData weapon)
    {
        if (!IsWithinRange(target, weapon))
            return 0f;

        float distance = Vector3Int.Distance(
            moveScr.CurrentCell,
            target
        );

        float evasion = 0f;

        if (!weapon.ignoreEvasion &&
            occupiedCells.TryGetValue(
                target,
                out ChapterMoveScr targetChapter))
        {
            ChapterScr targetState =
                targetChapter.GetComponent<ChapterScr>();

            if (targetState != null)
            {
                evasion = Mathf.Max(
                    0f,
                    targetState.evasion
                );
            }
        }

        float accuracy =
            (chapterScr.state.precision +
             chapterScr.stateBonus.precision +
             weapon.accuracy) / 2f;

        float chance =
            accuracy -
            CalculateInterference(distance, weapon) -
            livingCover -
            tacticalCover -
            evasion;

        // EMP ignores miss chance, but not solid walls.
        if (weapon.IsElectromagnetic &&
            weapon.electromagnetic.guaranteedHit)
        {
            chance = Mathf.Max(1f, chance);
        }

        return Mathf.Clamp(
            chance,
            0f,
            CanCritical(weapon) ? 2f : 1f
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
        Vector3 local =
            tilemap.CellToLocalInterpolated(
                new Vector3(
                    point.x,
                    point.y,
                    0f
                )
            );

        return tilemap.transform.TransformPoint(local);
    }

    // ==================================================
    // DDA RAY TRAVERSAL
    // ==================================================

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
            if (crossX &&
                crossY &&
                Mathf.Abs(tMaxX - tMaxY) <= Epsilon)
            {
                Vector3Int sideX = current +
                    new Vector3Int(stepX, 0, 0);

                Vector3Int sideY = current +
                    new Vector3Int(0, stepY, 0);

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
        WeaponData weapon)
    {
        Vector2 center = CellCenter(origin);

        List<Vector2> positions =
            new List<Vector2> { center };

        if (!weapon.cover.allowPeeking ||
            IsPenetrating(weapon) ||
            weapon.cover.peekOffset <= 0f)
            return positions;

        // Never leave the original cell.
        float offset = Mathf.Clamp(
            weapon.cover.peekOffset,
            0f,
            0.499f
        );

        Vector3Int toTarget = target - origin;

        foreach (Vector3Int direction in CardinalDirections)
        {
            Vector3Int wall = origin + direction;

            if (!solidmap.HasTile(wall))
                continue;

            // The wall must face the target.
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

                // Only real wall edges allow peeking.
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
        WeaponData weapon,
        List<ShotHit> hits)
    {
        float cover = 0f;

        float penalty =
            weapon.cover.ignoreLivingCover
                ? 0f
                : Mathf.Max(
                    0f,
                    weapon.cover.livingCoverPenalty
                );

        foreach (Vector3Int cell in cells)
        {
            if (cell == target ||
                cell == moveScr.CurrentCell)
                continue;

            if (!occupiedCells.TryGetValue(
                    cell,
                    out ChapterMoveScr chapter))
                continue;

            if (chapter == null ||
                IsShoulder(chapter, weapon))
                continue;

            ChapterScr state =
                chapter.GetComponent<ChapterScr>();

            if (state == null || state.IsDead)
                continue;

            if (hits != null &&
                weapon.cover.canHitIntermediateTargets)
            {
                float chance = CalculateChance(
                    cell,
                    cover,
                    0f,
                    weapon
                );

                hits.Add(
                    new ShotHit(state, chance)
                );
            }

            cover += penalty;
        }

        return cover;
    }

    // ==================================================
    // SHOT SIMULATION
    // ==================================================

    private ShotResult TraceShot(
        Vector3Int target,
        WeaponData weapon)
    {
        target.z = 0;

        Vector3Int origin = moveScr.CurrentCell;

        if (weapon == null ||
            target == origin ||
            !IsFloor(target) ||
            !IsWithinRange(target, weapon))
            return null;

        occupiedCells.TryGetValue(
            target,
            out ChapterMoveScr targetChapter
        );

        if (IsShoulder(targetChapter, weapon))
            return null;

        bool penetrating = IsPenetrating(weapon);

        List<Vector2> origins =
            GetPeekPositions(
                origin,
                target,
                weapon
            );

        Vector2 targetCenter = CellCenter(target);

        ShotResult bestResult = null;

        List<Vector3Int> rayCells =
            new List<Vector3Int>();

        List<Vector3Int> bestRayCells =
            new List<Vector3Int>();

        float radius = Mathf.Clamp(
            weapon.cover.targetExposureRadius,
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

            // Calculate target exposure.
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
                        weapon,
                        null
                    );

                float pointDistance =
                    (to - targetCenter).sqrMagnitude;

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

            // Fully hidden target.
            if (visiblePoints == 0)
                continue;

            float visibility =
                (float)visiblePoints /
                ExposurePoints.Length;

            float tacticalCover =
                (1f - visibility) *
                Mathf.Max(
                    0f,
                    weapon.cover.tacticalCoverPenalty
                );

            float chance = CalculateChance(
                target,
                bestLivingCover,
                tacticalCover,
                weapon
            );

            // Prefer the most effective firing position.
            if (bestResult != null)
            {
                bool worseChance =
                    chance < bestResult.targetChance;

                bool sameChance =
                    Mathf.Approximately(
                        chance,
                        bestResult.targetChance
                    );

                if (worseChance ||
                    (sameChance &&
                     visibility <= bestResult.visibility))
                    continue;
            }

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
                weapon,
                result.hits
            );

            if (targetChapter != null)
            {
                ChapterScr state =
                    targetChapter.GetComponent<ChapterScr>();

                if (state != null && !state.IsDead)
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
        if (!IsInitialized() ||
            activeWeapon == null)
            return 0f;

        target.z = 0;

        RefreshOccupiedCells();
        RefreshProvocateurs(activeWeapon);

        if (occupiedCells.ContainsKey(target) &&
            !IsValidTarget(target))
            return 0f;

        ShotResult result =
            TraceShot(target, activeWeapon);

        return result != null
            ? result.targetChance
            : 0f;
    }

    public float GetHitChance(
        Vector3Int target,
        WeaponData weapon)
    {
        if (!IsInitialized() || weapon == null)
            return 0f;

        target.z = 0;

        RefreshOccupiedCells();
        RefreshProvocateurs(weapon);

        if (occupiedCells.ContainsKey(target))
        {
            if (!IsBasicTarget(target, weapon))
                return 0f;

            if (availableProvocateurs.Count > 0 &&
                !availableProvocateurs.Contains(target))
                return 0f;
        }

        ShotResult result =
            TraceShot(target, weapon);

        return result != null
            ? result.targetChance
            : 0f;
    }

    public bool IsTargetAvailable(Vector3Int target)
    {
        if (!IsInitialized() ||
            activeWeapon == null)
            return false;

        target.z = 0;

        RefreshOccupiedCells();
        RefreshProvocateurs(activeWeapon);

        if (!IsValidTarget(target))
            return false;

        ShotResult result =
            TraceShot(target, activeWeapon);

        return result != null &&
               result.targetChance > 0f;
    }

    public float GetVisibility(Vector3Int target)
    {
        return GetVisibility(target, activeWeapon);
    }

    public float GetVisibility(
        Vector3Int target,
        WeaponData weapon)
    {
        if (!IsInitialized() ||
            weapon == null)
            return 0f;

        target.z = 0;

        RefreshOccupiedCells();

        ShotResult result =
            TraceShot(target, weapon);

        return result != null
            ? result.visibility
            : 0f;
    }

    // ==================================================
    // REACTION EVALUATION
    // ==================================================

    private bool CanEvaluateReaction(WeaponData weapon)
    {
        return IsInitialized() &&
               weapon != null &&
               weapon.reaction != null &&
               weapon.reaction.enabled &&
               !chapterScr.IsDead &&
               !chapterScr.IsCritical &&
               !chapterScr.isStan &&
               !battle.battleOver;
    }

    public bool PrepareReactionEvaluation(
        WeaponData weapon)
    {
        if (!CanEvaluateReaction(weapon))
            return false;

        RefreshOccupiedCells();
        RefreshProvocateurs(weapon);

        return true;
    }

    public float EvaluateReactionCell(
    Vector3Int target,
    WeaponData weapon)
    {
        if (!CanEvaluateReaction(weapon))
            return 0f;

        target.z = 0;

        if (!IsWithinRange(target, weapon))
            return 0f;

        if (occupiedCells.ContainsKey(target) &&
            availableProvocateurs.Count > 0 &&
            !availableProvocateurs.Contains(target))
            return 0f;

        ShotResult result =
            TraceShot(target, weapon);

        if (result == null)
            return 0f;

        return ModifyReactionChance(
            result.targetChance,
            weapon
        );
    }

    public float GetReactionHitChance(
        Vector3Int target,
        WeaponData weapon)
    {
        if (!PrepareReactionEvaluation(weapon))
            return 0f;

        return EvaluateReactionCell(
            target,
            weapon
        );
    }

    private float ModifyReactionChance(
        float chance,
        WeaponData weapon)
    {
        chance *= Mathf.Max(
            0f,
            weapon.reaction.accuracyMultiplier
        );

        if (weapon.IsElectromagnetic &&
            weapon.electromagnetic.guaranteedHit)
        {
            chance = Mathf.Max(1f, chance);
        }

        return Mathf.Clamp(
            chance,
            0f,
            CanCritical(weapon) ? 2f : 1f
        );
    }

    // ==================================================
    // NORMAL ATTACK
    // ==================================================

    private void Fire(
        Vector3Int target,
        ShotResult result)
    {
        if (!CanAttack(activeWeapon) ||
            result == null ||
            result.targetChance <= 0f)
            return;

        WeaponData firedWeapon = activeWeapon;

        int baseDamage =
            chapterScr.GetWeaponDamage(firedWeapon);

        int actionCost =
            Mathf.Max(1, firedWeapon.actionCost);

        isFiring = true;

        try
        {
            if (!chapterScr.SpendInitiative(actionCost))
                return;

            ChapterReactionScr.NotifyAttackStarted(
                battle,
                moveScr
            );

            if (chapterScr.IsDead ||
                chapterScr.IsCritical ||
                chapterScr.isStan ||
                battle.battleOver)
            {
                FinishAttack();
                return;
            }

            RefreshOccupiedCells();

            result = TraceShot(target, firedWeapon);

            if (result == null ||
                result.targetChance <= 0f)
            {
                FinishAttack();
                return;
            }

            OnFired?.Invoke();

            int attacks = Mathf.Max(
                1,
                firedWeapon.numberOfAttacks
            );

            for (int i = 0; i < attacks; i++)
            {
                if (chapterScr.IsDead ||
                    chapterScr.IsCritical ||
                    chapterScr.isStan ||
                    battle.battleOver)
                    break;

                if (i > 0)
                {
                    RefreshOccupiedCells();

                    if (!IsBasicTarget(
                            target,
                            firedWeapon))
                        break;

                    result = TraceShot(
                        target,
                        firedWeapon
                    );

                    if (result == null ||
                        result.targetChance <= 0f)
                        break;
                }

                ExecuteShot(
                    result,
                    firedWeapon,
                    baseDamage
                );
            }

            chapterScr.ConsumeBoost(firedWeapon);

            FinishAttack();
        }
        finally
        {
            isFiring = false;
        }
    }

    // ==================================================
    // REACTION ATTACK
    // ==================================================

    public bool TryReactionAttack(
        Vector3Int target,
        WeaponData weapon)
    {
        if (!CanEvaluateReaction(weapon) ||
            isFiring ||
            moveScr.IsMoving)
            return false;

        target.z = 0;

        RefreshOccupiedCells();
        RefreshProvocateurs(weapon);

        if (!IsBasicTarget(target, weapon))
            return false;

        if (availableProvocateurs.Count > 0 &&
            !availableProvocateurs.Contains(target))
            return false;

        ShotResult result =
            TraceShot(target, weapon);

        if (result == null ||
            ModifyReactionChance(
                result.targetChance,
                weapon
            ) <= 0f)
            return false;

        int damage = Mathf.Max(
            0,
            Mathf.RoundToInt(
                chapterScr.GetWeaponDamage(weapon) *
                weapon.reaction.damageMultiplier
            )
        );

        isFiring = true;

        try
        {
            int attacks = Mathf.Max(
                1,
                weapon.numberOfAttacks
            );

            for (int i = 0; i < attacks; i++)
            {
                if (chapterScr.IsDead ||
                    chapterScr.IsCritical ||
                    chapterScr.isStan ||
                    battle.battleOver)
                    break;

                RefreshOccupiedCells();

                if (!IsBasicTarget(target, weapon))
                    break;

                result = TraceShot(target, weapon);

                if (result == null)
                    break;

                result.targetChance =
                    ModifyReactionChance(
                        result.targetChance,
                        weapon
                    );

                if (result.targetChance <= 0f)
                    break;

                for (int j = 0; j < result.hits.Count; j++)
                {
                    ShotHit hit = result.hits[j];

                    hit.chance = ModifyReactionChance(
                        hit.chance,
                        weapon
                    );

                    result.hits[j] = hit;
                }

                ExecuteShot(
                    result,
                    weapon,
                    damage
                );
            }

            chapterScr.ConsumeBoost(weapon);

            if (!chapterScr.IsDead)
            {
                chapterScr.TickEffects(
                    EffectTime.onAttack
                );

                chapterScr.ApplyEffect();
            }

            return true;
        }
        finally
        {
            isFiring = false;
        }
    }

    // ==================================================
    // SHARED SHOT EXECUTION
    // ==================================================

    private void ExecuteShot(
        ShotResult result,
        WeaponData weapon,
        int baseDamage)
    {
        if (result == null)
            return;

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

        foreach (ShotHit hit in result.hits)
        {
            bool successful = ResolveHit(
                hit,
                baseDamage,
                weapon
            );

            if (successful &&
                weapon.cover.stopOnFirstHit)
                break;
        }
    }

    // ==================================================
    // HIT RESOLUTION
    // ==================================================

    private bool ResolveHit(
        ShotHit hit,
        int baseDamage,
        WeaponData weapon)
    {
        if (hit.chapter == null ||
            hit.chapter.IsDead ||
            hit.chance <= 0f)
            return false;

        float roll = Random.value;

        bool successful =
            hit.chance >= 1f ||
            roll < hit.chance;

        if (!successful)
        {
            if (debugAttack)
            {
                Debug.Log(
                    $"MISS: {hit.chapter.name}"
                );
            }

            return false;
        }

        bool critical =
            CanCritical(weapon) &&
            (hit.chance >= 2f ||
             roll < hit.chance - 1f);

        // ==============================================
        // DAMAGE
        // ==============================================

        int damage = critical
            ? Mathf.RoundToInt(
                baseDamage *
                weapon.critical.damageMultiplier
            )
            : baseDamage;

        damage = Mathf.Max(0, damage);

        if (weapon.IsElectromagnetic &&
            !weapon.electromagnetic.dealDirectDamage)
        {
            damage = 0;
        }

        if (damage > 0)
        {
            hit.chapter.TakeDamage(damage);
        }

        // ==============================================
        // ELECTROMAGNETIC HEATING
        // ==============================================

        if (weapon.IsElectromagnetic &&
            !hit.chapter.IsDead)
        {
            ApplyElectromagneticHit(
                hit.chapter,
                weapon,
                critical
            );
        }

        // ==============================================
        // WEAPON EFFECTS
        // ==============================================

        if (!hit.chapter.IsDead)
        {
            ApplyWeaponEffects(
                hit.chapter,
                weapon.onHitEffects
            );

            if (critical)
            {
                ApplyWeaponEffects(
                    hit.chapter,
                    weapon.onCriticalEffects
                );
            }
        }

        if (!chapterScr.IsDead)
        {
            chapterScr.TickEffects(
                EffectTime.onHit
            );
        }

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

        return true;
    }

    // ==================================================
    // ELECTROMAGNETIC
    // ==================================================

    private void ApplyElectromagneticHit(
        ChapterScr target,
        WeaponData weapon,
        bool critical)
    {
        float heating =
            weapon.electromagnetic.targetHeating;

        if (critical)
        {
            heating *= weapon
                .electromagnetic
                .criticalHeatingMultiplier;
        }

        int amount = Mathf.Max(
            0,
            Mathf.RoundToInt(heating)
        );

        if (amount <= 0)
            return;

        target.AddHeating(amount, true);

        if (debugAttack)
        {
            Debug.Log(
                $"EMP: {target.name} | " +
                $"Heating: +{amount}"
            );
        }
    }

    // ==================================================
    // WEAPON EFFECTS
    // ==================================================

    private void ApplyWeaponEffects(
        ChapterScr target,
        List<Effect> effects)
    {
        if (target == null ||
            target.IsDead ||
            effects == null)
            return;

        foreach (Effect template in effects)
        {
            if (template == null ||
                target.IsDead)
                continue;

            Effect effect = template.Clone();

            effect.source = chapterScr;

            target.AddEffect(effect);
        }
    }

    // ==================================================
    // FINISH ATTACK
    // ==================================================

    private void FinishAttack()
    {
        if (!chapterScr.IsDead)
        {
            chapterScr.TickEffects(
                EffectTime.onAttack
            );

            chapterScr.ApplyEffect();
        }

        CancelAttack();

        if (!battle.battleOver)
        {
            battle.FinishAction();
        }
    }

    // ==================================================
    // VISUALIZATION
    // ==================================================

    public static Color GetChanceColor(float chance)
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
        if (battle == null ||
            tile == null ||
            battle.highlightmap == null)
            return;

        battle.highlightmap.SetTile(
            cell,
            tile
        );

        battle.highlightmap.SetTileFlags(
            cell,
            TileFlags.None
        );

        battle.highlightmap.SetColor(
            cell,
            color
        );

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

                battle.highlightmap.SetTile(
                    cell,
                    null
                );
            }
        }

        drawnCells.Clear();
    }

    private void DrawAttackCell(Vector3Int cell)
    {
        if (!IsFloor(cell) ||
            cell == moveScr.CurrentCell)
            return;

        bool occupied =
            occupiedCells.ContainsKey(cell);

        if (occupied && !IsValidTarget(cell))
            return;

        ShotResult result =
            TraceShot(cell, activeWeapon);

        if (result == null ||
            result.targetChance <= 0f)
            return;

        int tileIndex = occupied ? 3 : 4;

        if (hasPreview && targetCell == cell)
        {
            tileIndex = 0;
        }

        SetHighlight(
            cell,
            battle.tiles[tileIndex],
            GetChanceColor(result.targetChance)
        );
    }

    private void Redraw()
    {
        ClearHighlights();

        if (!IsInitialized() ||
            !aimingAttack ||
            activeWeapon == null ||
            battle.highlightmap == null ||
            battle.tiles == null ||
            battle.tiles.Length < 5)
            return;

        FillAttackArea(
            activeWeapon,
            attackAreaBuffer
        );

        foreach (var pair in attackAreaBuffer)
        {
            Vector3Int cell = pair.Key;

            float chance = pair.Value;

            bool occupied =
                occupiedCells.ContainsKey(cell);

            int tileIndex =
                occupied ? 3 : 4;

            if (hasPreview &&
                targetCell == cell)
            {
                tileIndex = 0;
            }

            SetHighlight(
                cell,
                battle.tiles[tileIndex],
                GetChanceColor(chance)
            );
        }
    }
}