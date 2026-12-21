using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;
using Random = UnityEngine.Random;

[RequireComponent(typeof(ChapterMoveScr))]
[RequireComponent(typeof(ChapterScr))]
public class ChapterAttackScr : MonoBehaviour
{
    private Tilemap tilemap;
    private Tilemap solidmap;

    private BattleManagerScr battle;
    private ChapterMoveScr moveScr;
    private ChapterScr chaperScr;

    private WeaponData activeWeapon;

    private bool aimingAttack;
    private bool hasPreview;
    private Vector3Int targetCell;

    public event Action OnFired;

    [Header("Attack visualization")]
    [Min(1)]
    public int maxVisualRadius = 20;

    [Header("Living cover")]
    [Min(0f)]
    public float chapterCoverPenalty = 0.5f;

    [Min(0f)]
    public float shoulderDistance = 1.5f;

    [Header("Critical damage")]
    [Min(1f)]
    public float criticalMultiplier = 2f;

    [Header("Debug")]
    public bool debugAttack = false;

    public bool IsAiming => aimingAttack;
    public bool HasPreview => hasPreview;
    public Vector3Int TargetCell => targetCell;
    public WeaponData ActiveWeapon => activeWeapon;

    private readonly HashSet<Vector3Int> drawnCells =
        new HashSet<Vector3Int>();

    private readonly Dictionary<Vector3Int, ChapterMoveScr>
        occupiedCells =
            new Dictionary<Vector3Int, ChapterMoveScr>();

    [Header("Tactical cover")]
    public bool allowPeeking = true;

    [Range(0f, 2f)]
    public float peekCoverPenalty = 0.5f;

    private static readonly Vector3Int[] CardinalDirections = { Vector3Int.right, Vector3Int.left, Vector3Int.up, Vector3Int.down };
    private bool IsFreeCell(Vector3Int cell)
    {
        if (!tilemap.HasTile(cell))
            return false;

        if (solidmap.HasTile(cell))
            return false;

        if (occupiedCells.ContainsKey(cell))
            return false;

        if (cell == moveScr.CurrentCell)
            return false;

        return true;
    }

    private List<Vector3Int> GetPeekCells(
    Vector3Int origin,
    Vector3Int opponent)
    {
        List<Vector3Int> positions =
            new List<Vector3Int>();

        if (!allowPeeking || IsPenetrating())
            return positions;

        Vector3Int toOpponent = opponent - origin;

        foreach (Vector3Int direction in CardinalDirections)
        {
            Vector3Int wall = origin + direction;

            // Укриття має бути поруч із персонажем.
            if (!solidmap.HasTile(wall))
                continue;

            // Стіна повинна бути з боку противника.
            float dot = Vector3.Dot(
                (Vector3)direction,
                (Vector3)toOpponent
            );

            if (dot <= 0f)
                continue;

            // Два напрямки вздовж стіни.
            Vector3Int side = new Vector3Int(
                -direction.y,
                direction.x,
                0
            );

            for (int i = -1; i <= 1; i += 2)
            {
                Vector3Int offset = side * i;

                Vector3Int peekCell =
                    origin + offset;

                Vector3Int wallEdge =
                    wall + offset;

                // Тут має закінчуватися стіна.
                if (solidmap.HasTile(wallEdge))
                    continue;

                if (!IsFreeCell(peekCell))
                    continue;

                if (!tilemap.HasTile(wallEdge))
                    continue;

                if (!positions.Contains(peekCell))
                {
                    positions.Add(peekCell);
                }
            }
        }

        return positions;
    }
    // Результат проходження траєкторії.
    private class ShotResult
    {
        public bool blocked;
        public Vector3Int blockedCell;

        public float targetChance;

        public bool shooterPeeking;
        public bool targetPeeking;

        public Vector3Int shotOrigin;
        public Vector3Int shotTarget;

        public readonly List<ShotHit> hits =
            new List<ShotHit>();
    }

    // Потенційне влучання по персонажу.
    private struct ShotHit
    {
        public ChapterScr chapter;
        public Vector3Int cell;
        public float chance;

        public ShotHit(
            ChapterScr chapter,
            Vector3Int cell,
            float chance)
        {
            this.chapter = chapter;
            this.cell = cell;
            this.chance = chance;
        }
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
        chaperScr = GetComponent<ChapterScr>();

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

    public void StartAttack(WeaponData weapon = null)
    {
        if (!CanAttack()) return;

        CancelAttack();

        activeWeapon = weapon != null
            ? weapon
            : chaperScr.weapon;

        if (activeWeapon == null)
        {
            battle.CommandCancel();
            return;
        }

        aimingAttack = true;
        hasPreview = false;

        Redraw();
    }

    public void CancelAttack()
    {
        aimingAttack = false;
        hasPreview = false;

        activeWeapon = null;

        ClearHighlights();
    }

    private bool CanAttack()
    {
        if (battle == null ||
            tilemap == null ||
            solidmap == null ||
            moveScr == null ||
            chaperScr == null)
            return false;

        if (battle.SelectedChapter != moveScr)
            return false;

        if (!battle.CanControlChapter(moveScr))
            return false;

        return chaperScr.initiative > 0;
    }

    public void HandleAttackFinished(Vector3Int target)
    {
        if (!aimingAttack ||
            activeWeapon == null ||
            !CanAttack())
            return;

        target.z = 0;

        RefreshOccupiedCells();

        if (!IsValidTarget(target))
        {
            hasPreview = false;
            Redraw();
            return;
        }

        ShotResult result = TraceShot(target);

        // Не дозволяємо підтвердити постріл
        // по недоступній цілі.
        if (result.blocked ||
            result.targetChance <= 0f)
        {
            hasPreview = false;

            if (debugAttack)
            {
                Debug.Log(
                    $"Target unavailable: {target}. " +
                    $"Blocked: {result.blocked}. " +
                    $"Chance: {result.targetChance * 100f:F1}%"
                );
            }

            Redraw();
            return;
        }

        // Другий клік — підтвердження пострілу.
        if (hasPreview && targetCell == target)
        {
            Fire(target);
            return;
        }

        // Перший клік — прицілювання.
        targetCell = target;
        hasPreview = true;

        Redraw();
    }

    private bool IsValidTarget(Vector3Int target)
    {
        if (target == moveScr.CurrentCell)
            return false;

        if (!tilemap.HasTile(target))
            return false;

        if (solidmap.HasTile(target))
            return false;

        if (!occupiedCells.TryGetValue(
                target,
                out ChapterMoveScr chapter))
            return false;

        if (chapter == null)
            return false;

        // Правило плеча.
        if (IsShoulder(chapter))
            return false;

        return true;
    }

    // ==================================================
    // WEAPON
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

        // Зберігаємо початкову формулу дистанції.
        float range = distance + 1f;

        float minRange = activeWeapon.range[0];
        float maxRange = activeWeapon.range[1];

        float interference = 0f;

        if (range < minRange)
        {
            interference = minRange - range;
        }
        else if (range > maxRange)
        {
            interference = range - maxRange;
        }

        return interference *
            Mathf.Max(0f, activeWeapon.debuf);
    }

    private float CalculateChance( Vector3Int cell, float livingCover, float tacticalCover)
    {
        float distance = Vector3Int.Distance(
            moveScr.CurrentCell,
            cell
        );

        float accuracy =
            (chaperScr.state.precision +
             chaperScr.stateBonus.precision +
             activeWeapon.accuracy) / 2f;

        float distancePenalty =
            CalculateInterference(distance);

        return Mathf.Clamp(
            accuracy -
            distancePenalty -
            livingCover -
            tacticalCover,
            0f,
            2f
        );
    }

    // ==================================================
    // CHAPTERS
    // ==================================================

    private void RefreshOccupiedCells()
    {
        occupiedCells.Clear();

        foreach (var team in battle.teams)
        {
            foreach (var chapter in team.chapter)
            {
                if (chapter == null ||
                    chapter == moveScr ||
                    !chapter.gameObject.activeInHierarchy)
                    continue;

                Vector3Int cell = chapter.CurrentCell;
                cell.z = 0;

                occupiedCells[cell] = chapter;
            }
        }
    }

    private bool IsAlly(ChapterMoveScr chapter)
    {
        foreach (var team in battle.teams)
        {
            if (!team.chapter.Contains(moveScr))
                continue;

            return team.chapter.Contains(chapter);
        }

        return false;
    }

    private bool IsShoulder(ChapterMoveScr chapter)
    {
        if (chapter == null || !IsAlly(chapter))
            return false;

        float distance = Vector3Int.Distance(
            moveScr.CurrentCell,
            chapter.CurrentCell
        );

        return distance <= shoulderDistance;
    }

    // ==================================================
    // GRID TRAVERSAL
    // ==================================================

    // Повертає всі клітинки, яких торкається
    // пряма між центрами двох клітинок.
    //
    // При проходженні точно через кут
    // перевіряються обидві сусідні клітинки.
    private IEnumerable<Vector3Int> GetLineCells(
        Vector3Int from,
        Vector3Int to)
    {
        int x = from.x;
        int y = from.y;

        int dx = to.x - from.x;
        int dy = to.y - from.y;

        int nx = Mathf.Abs(dx);
        int ny = Mathf.Abs(dy);

        int signX = dx > 0 ? 1 : dx < 0 ? -1 : 0;
        int signY = dy > 0 ? 1 : dy < 0 ? -1 : 0;

        int ix = 0;
        int iy = 0;

        while (ix < nx || iy < ny)
        {
            long decision =
                (1L + 2L * ix) * ny -
                (1L + 2L * iy) * nx;

            if (decision == 0)
            {
                x += signX;
                y += signY;

                ix++;
                iy++;
            }
            else if (decision < 0)
            {
                x += signX;
                ix++;
            }
            else
            {
                y += signY;
                iy++;
            }

            yield return new Vector3Int(x, y, 0);
        }
    }

    // Перевірка кута при діагональному
    // переході між клітинками.
    private bool IsCornerBlocked(Vector3Int previous, Vector3Int current)
    {
        int dx = current.x - previous.x;
        int dy = current.y - previous.y;

        if (dx == 0 || dy == 0)
            return false;

        Vector3Int sideX = previous +
            new Vector3Int(dx, 0, 0);

        Vector3Int sideY = previous +
            new Vector3Int(0, dy, 0);

        return solidmap.HasTile(sideX) ||
               solidmap.HasTile(sideY);
    }

    private bool HasClearLine(
    Vector3Int from,
    Vector3Int to)
    {
        Vector3Int previous = from;

        foreach (Vector3Int cell in GetLineCells(from, to))
        {
            bool isWall = solidmap.HasTile(cell);

            if (!tilemap.HasTile(cell) && !isWall)
                return false;

            if (!IsPenetrating())
            {
                if (isWall ||
                    IsCornerBlocked(previous, cell))
                {
                    return false;
                }
            }

            previous = cell;
        }

        return true;
    }

    // ==================================================
    // SHOT SIMULATION
    // ==================================================

    // Єдине джерело розрахунку пострілу.
    //
    // Використовується для:
    // - зони стрільби;
    // - вибору цілі;
    // - шансу влучання;
    // - фактичного нанесення шкоди.
    private ShotResult TracePath(Vector3Int from, Vector3Int to, Vector3Int realTarget, bool shooterPeeking, bool targetPeeking)
    {
        ShotResult result = new ShotResult
        {
            shotOrigin = from,
            shotTarget = to,

            shooterPeeking = shooterPeeking,
            targetPeeking = targetPeeking
        };

        if (!HasClearLine(from, to))
        {
            result.blocked = true;
            return result;
        }

        float livingCover = 0f;

        HashSet<ChapterMoveScr> processed =
            new HashSet<ChapterMoveScr>();

        occupiedCells.TryGetValue(
            realTarget,
            out ChapterMoveScr targetChapter
        );

        foreach (Vector3Int cell in GetLineCells(from, to))
        {
            if (!occupiedCells.TryGetValue(
                    cell,
                    out ChapterMoveScr chapter))
                continue;

            if (chapter == null ||
                chapter == moveScr ||
                chapter == targetChapter ||
                IsShoulder(chapter))
                continue;

            if (!processed.Add(chapter))
                continue;

            ChapterScr state =
                chapter.GetComponent<ChapterScr>();

            if (state == null)
                continue;

            float chance = CalculateChance(
                chapter.CurrentCell,
                livingCover,
                0f
            );

            result.hits.Add(
                new ShotHit(
                    state,
                    chapter.CurrentCell,
                    chance
                )
            );

            livingCover += Mathf.Max(
                0f,
                chapterCoverPenalty
            );
        }

        float tacticalCover = targetPeeking
            ? peekCoverPenalty
            : 0f;

        result.targetChance = CalculateChance(
            realTarget,
            livingCover,
            tacticalCover
        );

        if (targetChapter != null)
        {
            if (IsShoulder(targetChapter))
            {
                result.targetChance = 0f;
                return result;
            }

            ChapterScr state =
                targetChapter.GetComponent<ChapterScr>();

            if (state != null)
            {
                result.hits.Add(
                    new ShotHit(
                        state,
                        realTarget,
                        result.targetChance
                    )
                );
            }
        }

        return result;
    }
    private ShotResult TraceShot(Vector3Int target)
    {
        ShotResult blockedResult = new ShotResult
        {
            blocked = true,
            targetChance = 0f
        };

        if (activeWeapon == null ||
            solidmap == null ||
            tilemap == null)
            return blockedResult;

        target.z = 0;

        Vector3Int origin = moveScr.CurrentCell;
        origin.z = 0;

        if (target == origin ||
            solidmap.HasTile(target) ||
            !tilemap.HasTile(target))
            return blockedResult;

        // 1. DIRECT SHOT
        // Якщо пряма видимість є,
        // виглядання не потрібне.

        if (HasClearLine(origin, target))
        {
            return TracePath(
                origin,
                target,
                target,
                false,
                false
            );
        }

        if (!allowPeeking)
            return blockedResult;

        // 2. PEEK POSITIONS

        List<Vector3Int> shooterPositions =
            GetPeekCells(origin, target);

        List<Vector3Int> targetPositions =
            GetPeekCells(target, origin);

        // Реальні позиції також є кандидатами.
        shooterPositions.Insert(0, origin);
        targetPositions.Insert(0, target);

        ShotResult bestResult = null;

        // 3. CHECK POSSIBLE TRAJECTORIES

        foreach (Vector3Int from in shooterPositions)
        {
            foreach (Vector3Int to in targetPositions)
            {
                if (from == to)
                    continue;

                bool shooterPeeking = from != origin;
                bool targetPeeking = to != target;

                if (!shooterPeeking && !targetPeeking)
                    continue;

                // Якщо з позиції стрільця видно
                // реальну ціль, не потрібно
                // використовувати її PeekCell.
                if (targetPeeking &&
                    HasClearLine(from, target))
                    continue;

                if (!HasClearLine(from, to))
                    continue;

                ShotResult candidate = TracePath(
                    from,
                    to,
                    target,
                    shooterPeeking,
                    targetPeeking
                );

                if (candidate.blocked)
                    continue;

                if (bestResult == null ||
                    candidate.targetChance >
                    bestResult.targetChance)
                {
                    bestResult = candidate;
                }
            }
        }

        // 4. RESULT

        return bestResult ?? blockedResult;
    }

    // ==================================================
    // PUBLIC ATTACK API
    // ==================================================

    public float GetHitChance(Vector3Int target)
    {
        if (activeWeapon == null)
            return 0f;

        RefreshOccupiedCells();

        ShotResult result = TraceShot(target);

        return result.blocked
            ? 0f
            : result.targetChance;
    }

    public bool IsTargetAvailable(Vector3Int target)
    {
        RefreshOccupiedCells();

        if (!IsValidTarget(target))
            return false;

        ShotResult result = TraceShot(target);

        return !result.blocked &&
               result.targetChance > 0f;
    }

    // ==================================================
    // FIRE
    // ==================================================

    private void Fire(Vector3Int target)
    {
        if (!CanAttack() ||
            activeWeapon == null)
            return;

        RefreshOccupiedCells();

        if (!IsValidTarget(target))
            return;

        // Повторна перевірка безпосередньо
        // перед виконанням пострілу.
        ShotResult result = TraceShot(target);

        if (result.blocked ||
            result.targetChance <= 0f)
        {
            hasPreview = false;
            Redraw();
            return;
        }

        // Зберігаємо характеристики зброї.
        // Події можуть змінити поточний стан атаки.
        int baseDamage = activeWeapon.damage;

        Vector3 from =
            tilemap.GetCellCenterWorld(
                moveScr.CurrentCell
            );

        Vector3 to =
            tilemap.GetCellCenterWorld(target);

        // Для нагріву атакуючої кібернетики.
        OnFired?.Invoke();

        // Усі шанси вже розраховані.
        // Смерть першого персонажа не змінює
        // траєкторію поточного пострілу.
        foreach (ShotHit hit in result.hits)
        {
            ResolveHit(hit, baseDamage);
        }

        if (debugAttack)
        {
            Debug.DrawLine(
                from,
                to,
                Color.red,
                3f
            );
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

        if (critical)
        {
            int damage = Mathf.RoundToInt(
                baseDamage * criticalMultiplier
            );

            hit.chapter.TakeDamage(damage);

            if (debugAttack)
            {
                Debug.Log(
                    $"CRITICAL | {hit.chapter.name} | " +
                    $"{damage} damage | " +
                    $"{hit.chance * 100f:F1}%"
                );
            }
        }
        else if (successful)
        {
            hit.chapter.TakeDamage(baseDamage);

            if (debugAttack)
            {
                Debug.Log(
                    $"HIT | {hit.chapter.name} | " +
                    $"{baseDamage} damage | " +
                    $"{hit.chance * 100f:F1}%"
                );
            }
        }
        else if (debugAttack)
        {
            Debug.Log(
                $"MISS | {hit.chapter.name} | " +
                $"{hit.chance * 100f:F1}%"
            );
        }
    }

    private void FinishAttack()
    {
        chaperScr.initiative = Mathf.Max(
            0,
            chaperScr.initiative - 1
        );

        chaperScr.TickEffects(EffectTime.onAttack);
        chaperScr.ApplyEffect();

        CancelAttack();

        battle.FinishAction();
    }

    // ==================================================
    // VISUALIZATION
    // ==================================================

    private Color GetChanceColor(float chance)
    {
        chance = Mathf.Clamp(chance, 0f, 2f);

        return Color.HSVToRGB(
            chance / 3f,
            1f,
            1f
        );
    }

    private void SetHighlight(
        Vector3Int cell,
        Tile tile,
        Color color)
    {
        if (tile == null) return;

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
        if (battle == null ||
            battle.highlightmap == null)
        {
            drawnCells.Clear();
            return;
        }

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

        drawnCells.Clear();
    }

    private void Redraw()
    {
        ClearHighlights();

        if (!aimingAttack ||
            activeWeapon == null ||
            solidmap == null ||
            battle.highlightmap == null ||
            battle.tiles == null ||
            battle.tiles.Length < 5)
            return;

        // Оновлюємо позиції лише один раз
        // на все перемальовування.
        RefreshOccupiedCells();

        Vector3Int origin = moveScr.CurrentCell;

        // Зона ефективності зброї.
        for (int x = -maxVisualRadius;
             x <= maxVisualRadius;
             x++)
        {
            for (int y = -maxVisualRadius;
                 y <= maxVisualRadius;
                 y++)
            {
                Vector3Int cell = origin +
                    new Vector3Int(x, y, 0);

                if (cell == origin)
                    continue;

                if (!tilemap.HasTile(cell) ||
                    solidmap.HasTile(cell))
                    continue;

                ShotResult result = TraceShot(cell);

                if (result.blocked ||
                    result.targetChance <= 0f)
                    continue;

                SetHighlight(
                    cell,
                    battle.tiles[4],
                    GetChanceColor(result.targetChance)
                );
            }
        }

        // Підсвітка доступних персонажів.
        foreach (var pair in occupiedCells)
        {
            Vector3Int cell = pair.Key;
            ChapterMoveScr chapter = pair.Value;

            if (chapter == null ||
                IsShoulder(chapter))
                continue;

            ShotResult result = TraceShot(cell);

            if (result.blocked ||
                result.targetChance <= 0f)
                continue;

            SetHighlight(
                cell,
                battle.tiles[3],
                GetChanceColor(result.targetChance)
            );
        }

        // Обрана ціль.
        if (hasPreview)
        {
            ShotResult result = TraceShot(targetCell);

            if (!result.blocked &&
                result.targetChance > 0f)
            {
                SetHighlight(
                    targetCell,
                    battle.tiles[0],
                    GetChanceColor(result.targetChance)
                );
            }
        }
    }
}