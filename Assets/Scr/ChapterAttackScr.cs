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

    public float coverPerUnit = 0.2f; // скільки шансу влучання забирає 1 одиниця товщини криття
    private const int SolidLayer = 3; // ваш layer solid
    private bool aimingAttack = false;
    private WeaponData activeWeapon; // зброя юніта або зброя кібернетики
    public event System.Action OnFired; // постріл зроблено (для нагріву кібернетики)

    // ---- подвійний клік ----
    private Vector3Int targetCell;
    private bool hasPreview = false;  // перший клік зроблено, ціль обрана

    // ---- візуалізація ----
    public int maxVisualRadius = 20;                       // макс. радіус показу зони (в клітинках)
    private const float MinChance = 0.01f;                 // 1%   -> червоний
    private const float MaxChance = 2f;                    // 200% -> зелений
    private const float MaxPenetrableThickness = 1f;     // перша перешкода тонша за це значення - простріляна
    private List<Vector3Int> drawnCells = new List<Vector3Int>();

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

    public void CancelAttack()
    {
        aimingAttack = false;
        hasPreview = false;
        ClearHighlights();
    }

    private float CalculateObstacle(Vector3 from, Vector3 to, Vector2 direction, float distance)
    {
        int mask = 1 << SolidLayer;
        RaycastHit2D[] forward = Physics2D.RaycastAll(from, direction, distance, mask);
        RaycastHit2D[] backward = Physics2D.RaycastAll(to, -direction, distance, mask);

        float total = 0f;
        int count = Mathf.Min(forward.Length, backward.Length);
        for (int i = 0; i < count; i++)
        {
            float enter = forward[i].distance;                      // відстань від стрільця до входу
            float exit = distance - backward[count - 1 - i].distance; // відстань від стрільця до виходу
            if (exit <= enter) continue;

            float thickness = exit - enter;
            if (i == 0 && thickness < MaxPenetrableThickness) continue; // перша перешкода простріляна - ігноруємо

            total += thickness;
        }
        return total;
    }

    // штраф за вихід за ефективну дистанцію зброї (логіка без змін, просто винесена в метод)
    private float CalculateInterference(float distance)
    {
        float interference = 0;
        if (activeWeapon.range[0] > distance + 1)
        {
            for (float j = distance + 1; j < activeWeapon.range[0]; j++)
            {
                interference += activeWeapon.debuf;
            }
        }
        else if (activeWeapon.range[1] < distance + 1)
        {
            for (float j = distance + 1; j > activeWeapon.range[0]; j--)
            {
                interference += activeWeapon.debuf;
            }
        }
        else
        {

        }
        return interference;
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
        OnFired?.Invoke();
        Vector3 from = tilemap.GetCellCenterWorld(moveScr.CurrentCell);
        Vector3 to = tilemap.GetCellCenterWorld(target);
        float distance = Vector2.Distance(from, to);
        Vector2 direction = ((Vector2)(to - from)).normalized;
        print("Distance: " + distance + " Direction: " + direction);

        if (distance > 0.01f)
        {
            float obstacle = 0f;
            bool penetrating = activeWeapon.weaponPower[0] == WeaponPower.penetratingShot;

            if (!penetrating)
            {
                obstacle = CalculateObstacle(from, to, direction, distance);

                if (obstacle >= 0.5f)
                {
                    print("Hit wall, thickness " + obstacle);
                    Debug.DrawLine(from, to, Color.red, 10f);
                    battle.CommandCancel();
                    chaperScr.initiative--; 
                    chaperScr.TickEffects(EffectTime.onAttack);
                    chaperScr.ApplyEffect(); // інакше stateBonus.precision залишиться старим
                    return; // куля застрягла в стіні, ціль не чіпаємо
                }
            }

            RaycastHit2D[] hits = Physics2D.RaycastAll(from, direction, distance);
            foreach (var hit in hits)
            {
                if (hit.collider.gameObject == gameObject) continue;
                if (hit.collider.gameObject.layer == SolidLayer) continue; // стіни вже враховані вище

                if (hit.collider.CompareTag("Chapter"))
                {
                    float i = Random.value;
                    float interference = CalculateInterference(distance);
                    float chance = (chaperScr.state.precision + chaperScr.stateBonus.precision + activeWeapon.accuracy) / 2 - (obstacle * coverPerUnit) - interference;
                    print((chance > i ? "Hit " : "No Hit ") + i + " (chance " + chance + ")" + interference + " " + distance);
                    if (chance > i)
                    {
                        hit.collider.gameObject.GetComponent<ChapterScr>().TakeDamage(activeWeapon.damage);
                    }
                }
                print(hit.collider.tag);

                if (!penetrating) break;
            }
        }

        Debug.DrawLine(from, to, Color.red, 10f);
        battle.CommandCancel();
    }

    // ================= Візуалізація =================

    // шанс з урахуванням зброї, стрільця, дистанції та криття (та сама формула, що й у пострілі)
    private float CalculateZoneChance(float distance, float obstacle)
    {
        return (chaperScr.state.precision + chaperScr.stateBonus.precision + activeWeapon.accuracy) / 2 - (obstacle * coverPerUnit) - CalculateInterference(distance);
    }

    // чи можна стріляти в клітинку (не заблоковано стіною)
    private bool IsTargetAvailable(Vector3Int targetCell)
    {
        Vector3 from = tilemap.GetCellCenterWorld(moveScr.CurrentCell);
        Vector3 to = tilemap.GetCellCenterWorld(targetCell);
        float distance = Vector2.Distance(from, to);
        if (distance <= 0.01f) return false;

        if (activeWeapon.weaponPower[0] == WeaponPower.penetratingShot) return true;

        Vector2 direction = ((Vector2)(to - from)).normalized;
        return CalculateObstacle(from, to, direction, distance) < MaxPenetrableThickness;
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

                float t = Mathf.InverseLerp(MinChance, MaxChance, chance);   // 0 = 1%, 1 = 200%
                Color color = Color.HSVToRGB(Mathf.Lerp(0f, 0.33f, t), 1f, 1f); // червоний -> жовтий -> зелений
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