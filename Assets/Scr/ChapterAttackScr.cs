using UnityEngine;
using UnityEngine.Tilemaps;
using System.Collections.Generic;
using Random = UnityEngine.Random;

[RequireComponent(typeof(ChapterMoveScr))]
public class ChapterAttackScr : MonoBehaviour
{
    private Tilemap tilemap;
    private BattleManagerScr battle;
    private ChapterMoveScr moveScr;
    private ChapterScr chaperScr;
[Header("Cover")]
public float maxCoverThickness = 0.95f;

    public float coverPerUnit = 0.2f; // скільки шансу влучання забирає 1 одиниця товщини криття
    private const int SolidLayer = 3; // ваш layer solid
    private bool aimingAttack = false;
    private WeaponData activeWeapon; // зброя юніта або зброя кібернетики
    public event System.Action OnFired; // постріл зроблено (для нагріву кібернетики)

    // ---- подвійний клік ----
    private Vector3Int targetCell;
    private bool hasPreview = false;  // перший клік зроблено, ціль обрана

    // ---- візуалізація ----
    public int maxVisualRadius = 20;
    [Header("Living cover")]
    public float chapterCoverPenalty = 0.5f;
    public float shoulderDistance = 1.5f;
    [Header("Critical damage")]
    public float criticalMultiplier = 2f;
    private const float MaxPenetrableThickness = 1f;     // перша перешкода тонша за це значення - простріляна
    private List<Vector3Int> drawnCells = new List<Vector3Int>();
    private bool IsAlly(ChapterMoveScr chapter)
    {
        foreach (var team in battle.teams)
        {
            if (team.chapter.Contains(moveScr))
            {
                return team.chapter.Contains(chapter);
            }
        }

        return false;
    }

    private bool IsShoulder(ChapterMoveScr chapter)
    {
        if (!IsAlly(chapter)) return false;

        float distance = Vector3Int.Distance(
            moveScr.CurrentCell,
            chapter.CurrentCell
        );

        return distance <= shoulderDistance;
    }
    private List<ChapterMoveScr> GetChaptersOnLine(
    Vector3Int target)
    {
        List<ChapterMoveScr> chapters =
            new List<ChapterMoveScr>();

        Vector3 from =
            tilemap.GetCellCenterWorld(moveScr.CurrentCell);

        Vector3 to =
            tilemap.GetCellCenterWorld(target);

        float distance = Vector2.Distance(from, to);

        if (distance <= 0.001f) return chapters;

        Vector2 direction =
            ((Vector2)(to - from)).normalized;

        RaycastHit2D[] hits = Physics2D.RaycastAll(
            from,
            direction,
            distance
        );

        System.Array.Sort(
            hits,
            (a, b) => a.distance.CompareTo(b.distance)
        );

        foreach (var hit in hits)
        {
            ChapterMoveScr chapter =
                hit.collider.GetComponentInParent<ChapterMoveScr>();

            if (chapter == null) continue;
            if (chapter == moveScr) continue;
            if (IsShoulder(chapter)) continue;
            if (chapters.Contains(chapter)) continue;

            chapters.Add(chapter);
        }

        return chapters;
    }

    private float CalculateChapterCover(Vector3Int target)
    {
        List<ChapterMoveScr> chapters =
            GetChaptersOnLine(target);

        float penalty = 0f;

        foreach (var chapter in chapters)
        {
            if (chapter.CurrentCell == target)
                break;

            penalty += chapterCoverPenalty;
        }

        return penalty;
    }

    private Color GetChanceColor(float chance)
    {
        chance = Mathf.Clamp(chance, 0f, 2f);

        return Color.HSVToRGB(
            chance / 3f,
            1f,
            1f
        );
    }

    private bool IsPenetrating()
    {
        return activeWeapon.weaponPower != null &&
               activeWeapon.weaponPower.Length > 0 &&
               activeWeapon.weaponPower[0] ==
                   WeaponPower.penetratingShot;
    }

    public void Initialize(Tilemap tilemaps, BattleManagerScr manager)
    {
        tilemap = tilemaps;
        battle = manager;
        moveScr = GetComponent<ChapterMoveScr>();
        chaperScr = GetComponent<ChapterScr>();
    }

    // ================= Керування зі сторони менеджера =================

    public void StartAttack(WeaponData weapon = null)
    {
        if (moveScr.IsMoving) return;
        activeWeapon = weapon != null ? weapon : chaperScr.weapon;
        aimingAttack = true;
        hasPreview = false;
        Redraw();
    }

    private void FinishAttack()
    {
        chaperScr.initiative = Mathf.Max(
            0,
            chaperScr.initiative - 1
        );

        chaperScr.TickEffects(EffectTime.onAttack);
        chaperScr.ApplyEffect();

        battle.FinishAction();
    }

    public void CancelAttack()
    {
        aimingAttack = false;
        hasPreview = false;
        ClearHighlights();
    }

    private float CalculateObstacle(Vector3 from, Vector3 to, Vector2 direction, float distance)
    {
        if (distance <= 0.001f) return 0f;

        float cellSize = Vector3.Distance(
            battle.solidmap.GetCellCenterWorld(Vector3Int.zero),
            battle.solidmap.GetCellCenterWorld(Vector3Int.right)
        );

        if (cellSize <= 0.001f) return 0f;

        float step = cellSize * 0.05f;

        int steps = Mathf.CeilToInt(distance / step);

        float segment = distance / steps;
        float thickness = 0f;

        for (int i = 0; i < steps; i++)
        {
            float traveled = (i + 0.5f) * segment;

            Vector3 point =
                from + (Vector3)direction * traveled;

            Vector3Int cell =
                battle.solidmap.WorldToCell(point);

            cell.z = 0;

            if (battle.solidmap.HasTile(cell))
            {
                thickness += segment / cellSize;
            }
        }

        return thickness;
    }

    // штраф за вихід за ефективну дистанцію зброї (логіка без змін, просто винесена в метод)
    private float CalculateInterference(float distance)
    {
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

        return interference * activeWeapon.debuf;
    }

    // 1-й клік по персонажу: обрати ціль; 2-й клік по тому ж персонажу: стріляти
    public void HandleAttackFinished(Vector3Int target)
    {
        if (!aimingAttack || moveScr.IsMoving || chaperScr.initiative <= 0) return;
        target.z = 0;

        // стріляти можна лише по персонажах
        if (target == moveScr.CurrentCell || !battle.IsCellOccupied(target, moveScr))
        {
            hasPreview = false;
            Redraw();
            return;
        }

        if (hasPreview && target == targetCell)
        {
            Fire(target);
            return;
        }

        // перший клік (або обрана інша ціль)
        targetCell = target;
        hasPreview = true;
        Redraw();
    }

    private void Fire(Vector3Int target)
    {
        if (activeWeapon == null) return;
        if (chaperScr.initiative <= 0) return;

        List<ChapterMoveScr> chapters =
            GetChaptersOnLine(target);

        // Розраховуємо шанси до нанесення шкоди.
        // Смерть першого персонажа не повинна
        // змінювати траєкторію поточного пострілу.

        List<float> chances = new List<float>();

        foreach (var chapter in chapters)
        {
            chances.Add(
                GetHitChance(chapter.CurrentCell)
            );
        }

        OnFired?.Invoke();

        for (int i = 0; i < chapters.Count; i++)
        {
            ChapterScr targetChapter =
                chapters[i].GetComponent<ChapterScr>();

            if (targetChapter == null) continue;

            float chance = chances[i];

            if (chance <= 0f) continue;

            float roll = Random.value;

            if (chance >= 2f || roll < chance - 1f)
            {
                int damage = Mathf.RoundToInt(
                    activeWeapon.damage * criticalMultiplier
                );

                targetChapter.TakeDamage(damage);

                Debug.Log("Critical Hit: " + damage);
            }
            else if (chance >= 1f || roll < chance)
            {
                targetChapter.TakeDamage(
                    activeWeapon.damage
                );

                Debug.Log("Hit: " + activeWeapon.damage);
            }
            else
            {
                Debug.Log("Miss");
            }
        }

        Debug.DrawLine(
            tilemap.GetCellCenterWorld(moveScr.CurrentCell),
            tilemap.GetCellCenterWorld(target),
            Color.red,
            2f
        );

        FinishAttack();
    }

    // ================= Візуалізація =================

    // шанс з урахуванням зброї, стрільця, дистанції та криття (та сама формула, що й у пострілі)
    private float CalculateZoneChance(float distance, float obstacle, float chapterCover = 0f)
    {
        if (!IsPenetrating())
        {
            if (obstacle + 0.001f >= maxCoverThickness)
                return 0f;
        }
        else
        {
            obstacle = 0f;
        }

        float accuracy =
            (chaperScr.state.precision +
             chaperScr.stateBonus.precision +
             activeWeapon.accuracy) / 2f;

        float coverPenalty = obstacle * coverPerUnit;

        float distancePenalty =
            CalculateInterference(distance);

        return Mathf.Clamp(
            accuracy -
            coverPenalty -
            distancePenalty -
            chapterCover,
            0f,
            2f
        );
    }

    public float GetHitChance(Vector3Int target)
    {
        if (activeWeapon == null) return 0f;

        Vector3 from =
            tilemap.GetCellCenterWorld(moveScr.CurrentCell);

        Vector3 to =
            tilemap.GetCellCenterWorld(target);

        float distance = Vector2.Distance(from, to);

        if (distance <= 0.001f) return 0f;

        Vector2 direction =
            ((Vector2)(to - from)).normalized;

        float obstacle = IsPenetrating()
            ? 0f
            : CalculateObstacle(
                from, to, direction, distance
            );

        float chapterCover =
            CalculateChapterCover(target);

        return CalculateZoneChance(
            distance,
            obstacle,
            chapterCover
        );
    }
    // чи можна стріляти в клітинку (не заблоковано стіною)
    private bool IsTargetAvailable(Vector3Int targetCell)
    {
        return GetHitChance(targetCell) > 0f;
    }

    private void SetHighlight(Vector3Int cell, Tile tile, Color color)
    {
        battle.highlightmap.SetTile(cell, tile);
        battle.highlightmap.SetTileFlags(cell, TileFlags.None);
        battle.highlightmap.SetColor(cell, color);
        drawnCells.Add(cell);
    }

    private void ClearHighlights()
    {
        if (battle == null) return;
        for (int i = 0; i < drawnCells.Count; i++)
        {
            battle.highlightmap.SetTileFlags(drawnCells[i], TileFlags.None);
            battle.highlightmap.SetColor(drawnCells[i], Color.white);
            battle.highlightmap.SetTile(drawnCells[i], null);
        }
        drawnCells.Clear();
    }

    // порядок: зона зброї (червоний -> зелений) -> доступні цілі -> обрана ціль
    private void Redraw()
    {
        ClearHighlights();
        if (!aimingAttack || battle.highlightmap == null || battle.tiles == null || battle.tiles.Length < 4) return;

        Vector3Int origin = moveScr.CurrentCell;
        Vector3 from = tilemap.GetCellCenterWorld(origin);
        bool penetrating = activeWeapon.weaponPower[0] == WeaponPower.penetratingShot;

        // зона ефективності зброї з урахуванням криття
        for (int x = -maxVisualRadius; x <= maxVisualRadius; x++)
        {
            for (int y = -maxVisualRadius; y <= maxVisualRadius; y++)
            {
                Vector3Int cell = origin + new Vector3Int(x, y, 0);
                if (cell == origin) continue;
                if (!tilemap.HasTile(cell) || battle.solidmap.HasTile(cell)) continue;

                Vector3 to = tilemap.GetCellCenterWorld(cell);
                float distance = Vector2.Distance(from, to);

                float obstacle = 0f;
                if (!penetrating)
                {
                    Vector2 direction = ((Vector2)(to - from)).normalized;
                    obstacle = CalculateObstacle(from, to, direction, distance);
                    if (obstacle >= MaxPenetrableThickness) continue; // куля застрягла б у стіні
                }

                float chance = CalculateZoneChance(distance, obstacle);
                if (chance <= 0f) continue; // шанс 0 і менше не показуємо
                Color color = GetChanceColor(chance);
                SetHighlight(cell, battle.tiles[4], color);
            }
        }

        // доступні цілі
        foreach (var team in battle.teams)
        {
            foreach (var chapter in team.chapter)
            {
                if (chapter.gameObject == gameObject) continue;
                if (!IsTargetAvailable(chapter.CurrentCell)) continue;
                SetHighlight(chapter.CurrentCell, battle.tiles[3], Color.white);
            }
        }

        // обрана ціль (після першого кліку)
        if (hasPreview)
            SetHighlight(targetCell, battle.tiles[0], Color.white);
    }
}