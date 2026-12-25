using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

[RequireComponent(typeof(ChapterScr))]
[RequireComponent(typeof(ChapterMoveScr))]
[RequireComponent(typeof(ChapterAttackScr))]
public class ChapterReactionScr : MonoBehaviour
{
    private BattleRulesScr Rules => battle != null ? battle.Rules : BattleRulesScr.Default;

    // ==================================================
    // VISUAL SETTINGS
    // ==================================================
    private static int nextReactionSourceId = 0;
    private int reactionSourceId;
    public Color directionColor => Rules.directionColor;

    public Color selectedDirectionColor => Rules.selectedDirectionColor;

    public Color previewColor => Rules.previewColor;

    public Color activeColor => Rules.activeColor;

    public Color blindColor => Rules.blindColor;

    public bool showBlindCells => Rules.showBlindCells;
    public bool colorByAccuracy => Rules.colorByAccuracy;
    public bool showActiveZone => Rules.showActiveZone;
    public bool showEnemyZones => Rules.showEnemyZones;

    public bool cancelOnOwnerMove => Rules.cancelOnOwnerMove;
    public bool cancelOnOwnerAttack => Rules.cancelOnOwnerAttack;
    public bool debugReaction => Rules.debugReaction;

    // ==================================================
    // REFERENCES
    // ==================================================

    private BattleManagerScr battle;
    private ChapterScr chapter;
    private ChapterMoveScr movement;
    private ChapterAttackScr attack;

    private Tilemap reactionMap;
    private Tile directionTile;
    private Tile zoneTile;

    // ==================================================
    // STATE
    // ==================================================

    private WeaponData activeWeapon;
    private Effect reactionEffect;

    private bool aiming;
    private bool hasPreview;
    private bool active;
    private bool resolving;

    private int directionIndex = -1;
    private int remainingShots;

    public bool IsAiming => aiming;
    public bool HasPreview => hasPreview;
    public bool IsActive => active;

    public int RemainingShots => remainingShots;
    public int DirectionIndex => directionIndex;

    public WeaponData ActiveWeapon => activeWeapon;

    public int RemainingTurns =>
        reactionEffect != null
            ? reactionEffect.effectTimer
            : 0;

    public event Action OnReactionChanged;

    // ==================================================
    // DIRECTIONS
    // ==================================================
    public bool TryGetPuppetAim(out Vector2 worldTarget)
    {
        worldTarget = Vector2.zero;

        if (!IsOperational())
            return false;

        if (movement.IsMoving)
            return false;

        if (!active && !(aiming && hasPreview))
            return false;

        if (directionIndex < 0 ||
            directionIndex >= Directions.Length)
            return false;

        Vector3Int direction = Directions[directionIndex];

        Vector3 origin = battle.tilemap.GetCellCenterWorld(
            movement.CurrentCell
        );

        Vector3 destination = battle.tilemap.GetCellCenterWorld(
            movement.CurrentCell + direction
        );

        Vector2 worldDirection = destination - origin;

        worldTarget = (Vector2)origin +
                      worldDirection.normalized * 20f;

        return true;
    }
    private static readonly Vector3Int[] Directions =
    {
        new Vector3Int(0, 1, 0),
        new Vector3Int(1, 1, 0),
        new Vector3Int(1, 0, 0),
        new Vector3Int(1, -1, 0),
        new Vector3Int(0, -1, 0),
        new Vector3Int(-1, -1, 0),
        new Vector3Int(-1, 0, 0),
        new Vector3Int(-1, 1, 0)
    };

    // ==================================================
    // SHARED VISUALIZATION
    // ==================================================

    private static readonly List<ChapterReactionScr>
        instances = new List<ChapterReactionScr>();

    private static readonly Dictionary<
        Tilemap, HashSet<Vector3Int>>
        drawnMaps =
            new Dictionary<
                Tilemap, HashSet<Vector3Int>>();

    private struct VisualCell
    {
        public Tile tile;
        public Color color;
        public float priority;

        public VisualCell(
            Tile tile,
            Color color,
            float priority)
        {
            this.tile = tile;
            this.color = color;
            this.priority = priority;
        }
    }

    // ==================================================
    // INITIALIZATION
    // ==================================================

    public void Initialize(
        BattleManagerScr manager,
        Tilemap visualizationMap,
        Tile direction,
        Tile zone)
    {
        Unsubscribe();
        if (reactionSourceId == 0)
        {
            reactionSourceId = ++nextReactionSourceId;
        }
        battle = manager;

        reactionMap = visualizationMap;
        directionTile = direction;
        zoneTile = zone;

        chapter = GetComponent<ChapterScr>();
        movement = GetComponent<ChapterMoveScr>();
        attack = GetComponent<ChapterAttackScr>();

        if (!instances.Contains(this))
            instances.Add(this);

        chapter.OnStateChanged += HandleStateChanged;
        chapter.OnEffectRemoved += HandleEffectRemoved;

        attack.OnFired += HandleOwnerAttack;
    }

    private void Unsubscribe()
    {
        if (chapter != null)
        {
            chapter.OnStateChanged -= HandleStateChanged;
            chapter.OnEffectRemoved -= HandleEffectRemoved;
        }

        if (attack != null)
            attack.OnFired -= HandleOwnerAttack;
    }

    private void OnDisable()
    {
        CancelReaction();

        instances.Remove(this);

        Unsubscribe();

        RefreshAllZones(battle);
    }

    // ==================================================
    // VALIDATION
    // ==================================================

    private bool IsOperational()
    {
        return battle != null &&
               !battle.battleOver &&
               chapter != null &&
               movement != null &&
               attack != null &&
               !chapter.IsDead &&
               !chapter.IsCritical &&
               !chapter.isStan &&
               gameObject.activeInHierarchy;
    }

    public bool CanActivate(WeaponData weapon)
    {
        if (!IsOperational() ||
            weapon == null ||
            weapon.reaction == null ||
            !weapon.reaction.enabled ||
            movement.IsMoving ||
            active ||
            chapter.HasEffect(EffectType.reaction))
            return false;

        if (battle.SelectedChapter != movement ||
            !battle.CanControlChapter(movement))
            return false;

        return chapter.initiative >=
               Mathf.Max(1, weapon.reaction.actionCost);
    }

    // ==================================================
    // AIMING
    // ==================================================

    public void StartReaction(WeaponData weapon = null)
    {
        if (chapter == null)
            return;

        WeaponData selectedWeapon =
            weapon != null ? weapon : chapter.weapon;

        CancelAiming();

        if (!CanActivate(selectedWeapon))
        {
            battle.CommandCancel();
            return;
        }

        activeWeapon = selectedWeapon;

        aiming = true;
        hasPreview = false;
        directionIndex = -1;

        NotifyChanged();
    }

    public void HandleCellClick(Vector3Int cell)
    {
        if (!aiming ||
            !CanActivate(activeWeapon))
            return;

        cell.z = 0;

        Vector3Int offset =
            cell - movement.CurrentCell;

        int index = Array.IndexOf(
            Directions,
            offset
        );

        if (index < 0)
            return;

        if (hasPreview &&
            directionIndex == index)
        {
            ConfirmReaction();
            return;
        }

        directionIndex = index;
        hasPreview = true;

        NotifyChanged();
    }

    public void CancelAiming()
    {
        if (!aiming)
            return;

        aiming = false;
        hasPreview = false;

        if (!active)
        {
            activeWeapon = null;
            directionIndex = -1;
        }

        NotifyChanged();
    }

    // ==================================================
    // ACTIVATION
    // ==================================================

    private void ConfirmReaction()
    {
        if (!hasPreview ||
            directionIndex < 0 ||
            !CanActivate(activeWeapon))
            return;

        if (GetZoneCells().Count == 0)
            return;

        WeaponData weapon = activeWeapon;

        Effect effect = new Effect
        {
            effectType = EffectType.reaction,
            effectTime = EffectTime.onTurn,

            effectTimer = Mathf.Max(
                1,
                weapon.reaction.duration
            ),

            effectPower = weapon.reaction.shots,

            source = chapter,
            sourceId = reactionSourceId
        };

        if (!chapter.TryAddEffect(effect))
            return;

        // Find the actual runtime effect.
        reactionEffect = null;

        foreach (Effect item in chapter.effects)
        {
            if (item != null && item.effectType == EffectType.reaction && item.sourceId == reactionSourceId) 
            {
                reactionEffect = item;
                break;
            }
        }

        if (reactionEffect == null)
            return;

        int cost = Mathf.Max(
            1,
            weapon.reaction.actionCost
        );

        if (!chapter.SpendInitiative(cost))
        {
            CancelReaction();
            return;
        }

        remainingShots = Mathf.Max(
            1,
            weapon.reaction.shots
        );

        aiming = false;
        hasPreview = false;
        active = true;

        NotifyChanged();

        battle.FinishAction();
    }

    // ==================================================
    // SECTOR GEOMETRY
    // ==================================================

    public bool IsInsideSector(Vector3Int cell)
    {
        if (activeWeapon == null ||
            directionIndex < 0 ||
            directionIndex >= Directions.Length)
            return false;

        Vector3Int delta =
            cell - movement.CurrentCell;

        Vector2 offset =
            new Vector2(delta.x, delta.y);

        if (offset.sqrMagnitude <= 0f)
            return false;

        float radius = activeWeapon.reaction.range;

        if (activeWeapon.maximumRange > 0f)
        {
            radius = Mathf.Min(
                radius,
                activeWeapon.maximumRange
            );
        }

        if (offset.sqrMagnitude > radius * radius)
            return false;

        Vector3Int selected =
            Directions[directionIndex];

        Vector2 forward = new Vector2(
            selected.x,
            selected.y
        );

        float angle = Vector2.Angle(
            forward,
            offset
        );

        return angle <=
            activeWeapon.reaction.angle * 0.5f
            + 0.001f;
    }

    public Dictionary<Vector3Int, float> GetZoneCells()
    {
        Dictionary<Vector3Int, float> result =
            new Dictionary<Vector3Int, float>();

        if (!IsOperational() ||
            activeWeapon == null ||
            directionIndex < 0)
            return result;

        Vector3Int origin = movement.CurrentCell;

        int radius = Mathf.CeilToInt(
            activeWeapon.reaction.range
        );

        if (activeWeapon.maximumRange > 0f)
        {
            radius = Mathf.Min(
                radius,
                Mathf.CeilToInt(
                    activeWeapon.maximumRange
                )
            );
        }

        for (int x = -radius; x <= radius; x++)
        {
            for (int y = -radius; y <= radius; y++)
            {
                Vector3Int cell = origin +
                    new Vector3Int(x, y, 0);

                if (!IsInsideSector(cell))
                    continue;

                if (!battle.tilemap.HasTile(cell) ||
                    battle.solidmap.HasTile(cell))
                    continue;

                float chance =
                    attack.GetReactionHitChance(
                        cell,
                        activeWeapon
                    );

                if (chance > 0f)
                    result[cell] = chance;
            }
        }

        return result;
    }

    // ==================================================
    // TEAM RELATIONS
    // ==================================================

    private bool IsEnemy(ChapterMoveScr target)
    {
        if (target == null ||
            target == movement)
            return false;

        int ownerTeam = -1;
        int targetTeam = -1;

        for (int i = 0; i < battle.teams.Count; i++)
        {
            TeamScr team = battle.teams[i];

            if (team == null)
                continue;

            if (team.chapter.Contains(movement))
                ownerTeam = i;

            if (team.chapter.Contains(target))
                targetTeam = i;
        }

        if (ownerTeam < 0 ||
            targetTeam < 0 ||
            ownerTeam == targetTeam)
            return false;

        int[] enemies =
            battle.teams[ownerTeam].enemy;

        if (enemies == null)
            return false;

        return Array.IndexOf(
            enemies,
            targetTeam
        ) >= 0;
    }

    // ==================================================
    // REACTION TRIGGER
    // ==================================================

    public bool TryReact(
        ChapterMoveScr target,
        bool attackTrigger)
    {
        if (!active ||
            resolving ||
            !IsOperational() ||
            remainingShots <= 0 ||
            activeWeapon == null ||
            !IsEnemy(target))
            return false;

        if (movement.IsMoving)
            return false;

        if (attackTrigger &&
            !activeWeapon.reaction.triggerOnAttack)
            return false;

        if (!attackTrigger &&
            !activeWeapon.reaction.triggerOnMove)
            return false;

        ChapterScr targetState =
            target.GetComponent<ChapterScr>();

        if (targetState == null ||
            targetState.IsDead ||
            targetState.IsCritical)
            return false;

        if (!IsInsideSector(target.CurrentCell))
            return false;

        WeaponData weapon = activeWeapon;

        if (attack.GetReactionHitChance(
                target.CurrentCell,
                weapon) <= 0f)
            return false;

        resolving = true;

        bool fired = false;

        try
        {
            fired = attack.TryReactionAttack(
                target.CurrentCell,
                weapon
            );

            if (!fired)
                return false;

            remainingShots--;

            if (reactionEffect != null)
            {
                reactionEffect.effectPower =
                    remainingShots;
            }

            if (weapon.reaction.interruptMovement &&
                target.IsMoving)
            {
                target.StopMovement();
            }

            if (debugReaction)
            {
                Debug.Log(
                    $"{name} REACTION -> {target.name}" +
                    $" | Remaining: {remainingShots}"
                );
            }

            if (remainingShots <= 0)
                CancelReaction();

            return true;
        }
        finally
        {
            resolving = false;

            NotifyChanged();
        }
    }

    // ==================================================
    // GLOBAL NOTIFICATIONS
    // ==================================================

    public static void NotifyCellEntered(
        BattleManagerScr manager,
        ChapterMoveScr target)
    {
        ChapterReactionScr[] snapshot =
            instances.ToArray();

        foreach (ChapterReactionScr item in snapshot)
        {
            if (item == null ||
                item.battle != manager)
                continue;

            if (item.movement == target)
            {
                if (item.cancelOnOwnerMove)
                    item.CancelReaction();

                continue;
            }

            if (target == null ||
                !target.IsMoving)
                break;

            item.TryReact(target, false);
        }

        RefreshAllZones(manager);
    }

    public static void NotifyAttackStarted(
        BattleManagerScr manager,
        ChapterMoveScr target)
    {
        ChapterReactionScr[] snapshot =
            instances.ToArray();

        foreach (ChapterReactionScr item in snapshot)
        {
            if (item == null ||
                item.battle != manager ||
                item.movement == target)
                continue;

            if (target == null)
                break;

            ChapterScr state =
                target.GetComponent<ChapterScr>();

            if (state == null ||
                state.IsDead ||
                state.IsCritical ||
                state.isStan)
                break;

            item.TryReact(target, true);
        }

        RefreshAllZones(manager);
    }

    // ==================================================
    // LIFECYCLE
    // ==================================================

    private void HandleOwnerAttack()
    {
        if (cancelOnOwnerAttack && !resolving)
            CancelReaction();
    }

    private void HandleStateChanged()
    {
        if (!IsOperational())
        {
            CancelReaction();
            return;
        }

        RefreshAllZones(battle);
    }

    private void HandleEffectRemoved(Effect effect)
    {
        if (effect == null ||
            effect != reactionEffect)
            return;

        reactionEffect = null;

        ResetReaction();

        NotifyChanged();
    }

    public void CancelReaction()
    {
        bool changed =
            active || aiming || reactionEffect != null;

        Effect effect = reactionEffect;

        reactionEffect = null;

        ResetReaction();

        if (chapter != null &&
            effect != null &&
            chapter.effects.Contains(effect))
        {
            // Remove only this reaction's effect.
            effect.effectTimer = 0;

            chapter.RemoveEffect();
            chapter.ApplyEffect();
        }

        if (changed)
            NotifyChanged();
    }

    private void ResetReaction()
    {
        active = false;
        aiming = false;
        hasPreview = false;

        activeWeapon = null;
        directionIndex = -1;
        remainingShots = 0;
    }

    private void NotifyChanged()
    {
        OnReactionChanged?.Invoke();

        RefreshAllZones(battle);
    }

    // ==================================================
    // VISUALIZATION
    // ==================================================

    private bool CanShowActiveZone()
    {
        if (!active ||
            !showActiveZone ||
            !IsOperational())
            return false;

        if (showEnemyZones)
            return true;

        if (battle.playerTeam < 0 ||
            battle.playerTeam >= battle.teams.Count)
            return false;

        return battle.teams[battle.playerTeam]
            .chapter.Contains(movement);
    }

    private Color GetZoneColor(float chance)
    {
        Color color = active
            ? activeColor
            : previewColor;

        if (!colorByAccuracy)
            return color;

        Color accuracyColor = Color.HSVToRGB(
            Mathf.Clamp(chance, 0f, 2f) / 3f,
            1f,
            1f
        );

        accuracyColor.a = color.a;

        return accuracyColor;
    }

    private static void AddVisual(
        Dictionary<Vector3Int, VisualCell> buffer,
        Vector3Int cell,
        Tile tile,
        Color color,
        float priority)
    {
        if (tile == null)
            return;

        if (buffer.TryGetValue(
                cell,
                out VisualCell previous) &&
            previous.priority > priority)
            return;

        buffer[cell] = new VisualCell(
            tile,
            color,
            priority
        );
    }

    private void CollectVisuals(
        Dictionary<Vector3Int, VisualCell> buffer)
    {
        if (!IsOperational())
            return;

        bool showPreview =
            aiming && hasPreview;

        if (showPreview || CanShowActiveZone())
        {
            Dictionary<Vector3Int, float> zone =
                GetZoneCells();

            foreach (var pair in zone)
            {
                AddVisual(
                    buffer,
                    pair.Key,
                    zoneTile,
                    GetZoneColor(pair.Value),
                    (showPreview ? 10f : 0f)
                    + pair.Value
                );
            }

            if (showBlindCells)
                CollectBlindCells(buffer, zone);
        }

        if (!aiming)
            return;

        for (int i = 0; i < Directions.Length; i++)
        {
            Vector3Int cell =
                movement.CurrentCell + Directions[i];

            AddVisual(
                buffer,
                cell,
                directionTile,
                i == directionIndex
                    ? selectedDirectionColor
                    : directionColor,
                100f
            );
        }
    }

    private void CollectBlindCells(
        Dictionary<Vector3Int, VisualCell> buffer,
        Dictionary<Vector3Int, float> zone)
    {
        int radius = Mathf.CeilToInt(
            activeWeapon.reaction.range
        );

        for (int x = -radius; x <= radius; x++)
        {
            for (int y = -radius; y <= radius; y++)
            {
                Vector3Int cell =
                    movement.CurrentCell +
                    new Vector3Int(x, y, 0);

                if (!IsInsideSector(cell) ||
                    zone.ContainsKey(cell) ||
                    !battle.tilemap.HasTile(cell) ||
                    battle.solidmap.HasTile(cell))
                    continue;

                AddVisual(
                    buffer,
                    cell,
                    zoneTile,
                    blindColor,
                    -1f
                );
            }
        }
    }

    public static void RefreshAllZones(
        BattleManagerScr manager)
    {
        if (manager == null)
            return;

        Tilemap map = manager.reactionmap;

        if (map == null)
            return;

        if (!drawnMaps.TryGetValue(
                map,
                out HashSet<Vector3Int> drawn))
        {
            drawn = new HashSet<Vector3Int>();

            drawnMaps[map] = drawn;
        }

        foreach (Vector3Int cell in drawn)
        {
            map.SetTileFlags(cell, TileFlags.None);
            map.SetColor(cell, Color.white);
            map.SetTile(cell, null);
        }

        drawn.Clear();

        if (manager.battleOver)
            return;

        Dictionary<Vector3Int, VisualCell> buffer =
            new Dictionary<Vector3Int, VisualCell>();

        foreach (ChapterReactionScr item in instances)
        {
            if (item == null ||
                item.battle != manager ||
                item.reactionMap != map)
                continue;

            item.CollectVisuals(buffer);
        }

        foreach (var pair in buffer)
        {
            map.SetTile(
                pair.Key,
                pair.Value.tile
            );

            map.SetTileFlags(
                pair.Key,
                TileFlags.None
            );

            map.SetColor(
                pair.Key,
                pair.Value.color
            );

            drawn.Add(pair.Key);
        }
    }
}