using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

[RequireComponent(typeof(ChapterScr))]
[RequireComponent(typeof(ChapterMoveScr))]
[RequireComponent(typeof(ChapterAttackScr))]
public class ChapterReactionScr : MonoBehaviour
{
    // ==================================================
    // GLOBAL RULES
    // ==================================================

    public Color directionColor =>
        battle.rules.directionColor;

    public Color selectedDirectionColor =>
        battle.rules.selectedDirectionColor;

    public Color previewColor =>
        battle.rules.previewColor;

    public Color activeColor =>
        battle.rules.activeColor;

    public Color blindColor =>
        battle.rules.blindColor;

    public bool showBlindCells =>
        battle.rules.showBlindCells;

    public bool colorByAccuracy =>
        battle.rules.colorByAccuracy;

    public bool showActiveZone =>
        battle.rules.showActiveZone;

    public bool showEnemyZones =>
        battle.rules.showEnemyZones;

    public bool cancelOnOwnerMove =>
        battle.rules.cancelOnOwnerMove;

    public bool cancelOnOwnerAttack =>
        battle.rules.cancelOnOwnerAttack;

    public bool debugReaction =>
        battle.rules.debugReaction;

    // ==================================================
    // GLOBAL RESOURCES
    // ==================================================

    private Tilemap reactionMap =>
        battle.reactionmap;

    private Tile directionTile =>
        battle.reactionDirectionTile;

    private Tile zoneTile =>
        battle.reactionZoneTile;

    private BattleManagerScr battle;
    private ChapterScr chapter;
    private ChapterMoveScr movement;
    private ChapterAttackScr attack;

    // ==================================================
    // STATE
    // ==================================================

    private static int nextReactionSourceId;
    private int reactionSourceId;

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
        Tilemap, VisualCache> drawnMaps =
            new Dictionary<Tilemap, VisualCache>();

    private readonly Dictionary<Vector3Int, float>
        zoneBuffer =
            new Dictionary<Vector3Int, float>();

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

    private class VisualCache
    {
        public Dictionary<Vector3Int, VisualCell> drawn =
            new Dictionary<Vector3Int, VisualCell>();

        public Dictionary<Vector3Int, VisualCell> buffer =
            new Dictionary<Vector3Int, VisualCell>();

        public bool refreshing;
        public bool pending;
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
        Initialize(manager);
    }

    public void Initialize(BattleManagerScr manager)
    {
        Unsubscribe();

        battle = manager;

        if (battle == null || battle.rules == null)
        {
            Debug.LogError(
                $"Reaction initialization failed: {name}",
                this
            );

            return;
        }

        if (reactionSourceId == 0)
        {
            reactionSourceId = ++nextReactionSourceId;
        }

        chapter = GetComponent<ChapterScr>();
        movement = GetComponent<ChapterMoveScr>();
        attack = GetComponent<ChapterAttackScr>();

        if (isActiveAndEnabled)
        {
            Register();
        }
    }

    private void Register()
    {
        if (chapter == null || attack == null)
            return;

        Unsubscribe();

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
        {
            attack.OnFired -= HandleOwnerAttack;
        }
    }

    private void OnEnable()
    {
        if (battle != null)
        {
            Register();

            RefreshAllZones(battle);
        }
    }

    private void OnDisable()
    {
        instances.Remove(this);

        Unsubscribe();

        CancelReaction();

        RefreshAllZones(battle);
    }

    // ==================================================
    // VALIDATION
    // ==================================================

    private bool IsOperational()
    {
        return battle != null &&
               battle.rules != null &&
               !battle.battleOver &&
               chapter != null &&
               movement != null &&
               attack != null &&
               !chapter.IsDead &&
               !chapter.IsCritical &&
               !chapter.isStan &&
               isActiveAndEnabled;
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
               Mathf.Max(
                   1,
                   weapon.reaction.actionCost
               );
    }

    // ==================================================
    // PUPPET
    // ==================================================

    public bool TryGetPuppetAim(out Vector2 worldTarget)
    {
        worldTarget = Vector2.zero;

        if (!IsOperational() ||
            movement.IsMoving)
            return false;

        if (!active && !(aiming && hasPreview))
            return false;

        if (directionIndex < 0 ||
            directionIndex >= Directions.Length)
            return false;

        Vector3Int direction =
            Directions[directionIndex];

        Vector3 origin =
            battle.tilemap.GetCellCenterWorld(
                movement.CurrentCell
            );

        Vector3 destination =
            battle.tilemap.GetCellCenterWorld(
                movement.CurrentCell + direction
            );

        Vector2 worldDirection =
            destination - origin;

        worldTarget =
            (Vector2)origin +
            worldDirection.normalized * 20f;

        return true;
    }

    // ==================================================
    // AIMING
    // ==================================================

    public void StartReaction(WeaponData weapon = null)
    {
        if (chapter == null || battle == null)
            return;

        WeaponData selectedWeapon =
            weapon != null
                ? weapon
                : chapter.weapon;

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

        FillZoneCells(zoneBuffer);

        if (zoneBuffer.Count == 0)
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

        reactionEffect = null;

        foreach (Effect item in chapter.effects)
        {
            if (item != null &&
                item.effectType == EffectType.reaction &&
                item.sourceId == reactionSourceId)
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

    private float GetSectorRadius()
    {
        if (activeWeapon == null ||
            activeWeapon.reaction == null)
            return 0f;

        float radius =
            activeWeapon.reaction.range;

        if (activeWeapon.maximumRange > 0f)
        {
            radius = Mathf.Min(
                radius,
                activeWeapon.maximumRange
            );
        }

        return radius;
    }

    public bool IsInsideSector(Vector3Int cell)
    {
        if (activeWeapon == null ||
            activeWeapon.reaction == null ||
            movement == null ||
            directionIndex < 0 ||
            directionIndex >= Directions.Length)
            return false;

        Vector3Int delta =
            cell - movement.CurrentCell;

        Vector2 offset =
            new Vector2(delta.x, delta.y);

        if (offset.sqrMagnitude <= 0f)
            return false;

        float radius = GetSectorRadius();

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

    // ==================================================
    // ZONE EVALUATION
    // ==================================================

    public Dictionary<Vector3Int, float> GetZoneCells()
    {
        Dictionary<Vector3Int, float> result =
            new Dictionary<Vector3Int, float>();

        FillZoneCells(result);

        return result;
    }

    private void FillZoneCells(
        Dictionary<Vector3Int, float> result)
    {
        result.Clear();

        if (!IsOperational() ||
            activeWeapon == null ||
            directionIndex < 0 ||
            directionIndex >= Directions.Length)
            return;

        // Prepare unit occupancy and provocateurs once.

        if (!attack.PrepareReactionEvaluation(
                activeWeapon))
            return;

        Vector3Int origin =
            movement.CurrentCell;

        int radius =
            Mathf.CeilToInt(GetSectorRadius());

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

                // Reuse the prepared attack cache.

                float chance =
                    attack.EvaluateReactionCell(
                        cell,
                        activeWeapon
                    );

                if (chance > 0f)
                {
                    result[cell] = chance;
                }
            }
        }
    }

    // ==================================================
    // TEAM RELATIONS
    // ==================================================

    private bool IsEnemy(ChapterMoveScr target)
    {
        if (target == null ||
            target == movement ||
            battle == null)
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

        resolving = true;

        try
        {
            // TryReactionAttack already validates
            // target accuracy and availability.

            bool fired = attack.TryReactionAttack(
                target.CurrentCell,
                weapon
            );

            if (!fired)
                return false;

            // Reaction may have been cancelled
            // by an effect during the attack.

            if (active)
            {
                remainingShots--;

                if (reactionEffect != null)
                {
                    reactionEffect.effectPower =
                        remainingShots;
                }
            }

            if (weapon.reaction.interruptMovement &&
                target != null &&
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
            {
                CancelReaction();
            }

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
        if (manager == null || target == null)
            return;

        ChapterReactionScr[] snapshot =
            instances.ToArray();

        foreach (ChapterReactionScr item in snapshot)
        {
            if (item == null ||
                item.battle != manager ||
                !item.isActiveAndEnabled)
                continue;

            if (item.movement == target)
            {
                if (item.cancelOnOwnerMove)
                {
                    item.CancelReaction();
                }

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
        if (manager == null || target == null)
            return;

        ChapterReactionScr[] snapshot =
            instances.ToArray();

        ChapterScr state =
            target.GetComponent<ChapterScr>();

        foreach (ChapterReactionScr item in snapshot)
        {
            if (item == null ||
                item.battle != manager ||
                item.movement == target ||
                !item.isActiveAndEnabled)
                continue;

            if (target == null ||
                state == null ||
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
        {
            CancelReaction();
        }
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
            active ||
            aiming ||
            reactionEffect != null;

        Effect effect = reactionEffect;

        reactionEffect = null;

        ResetReaction();

        if (chapter != null &&
            effect != null &&
            chapter.effects.Contains(effect))
        {
            // Remove only this reaction's effect.

            chapter.RemoveEffectsFromSource(
                chapter,
                reactionSourceId
            );
        }

        if (changed)
        {
            NotifyChanged();
        }
    }

    private void ResetReaction()
    {
        active = false;
        aiming = false;
        hasPreview = false;

        activeWeapon = null;
        directionIndex = -1;
        remainingShots = 0;

        zoneBuffer.Clear();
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
            !IsOperational() ||
            !showActiveZone)
            return false;

        if (showEnemyZones)
            return true;

        if (battle.playerTeam < 0 ||
            battle.playerTeam >= battle.teams.Count)
            return false;

        TeamScr playerTeam =
            battle.teams[battle.playerTeam];

        return playerTeam != null &&
               playerTeam.chapter.Contains(movement);
    }

    private Color GetZoneColor(float chance)
    {
        Color color = active
            ? activeColor
            : previewColor;

        if (!colorByAccuracy)
            return color;

        // Shared attack and reaction color calculation.

        Color accuracyColor =
            ChapterAttackScr.GetChanceColor(chance);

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
            FillZoneCells(zoneBuffer);

            foreach (var pair in zoneBuffer)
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
            {
                CollectBlindCells(
                    buffer,
                    zoneBuffer
                );
            }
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
        int radius =
            Mathf.CeilToInt(GetSectorRadius());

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

    // ==================================================
    // SHARED MAP UPDATE
    // ==================================================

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
                out VisualCache cache))
        {
            cache = new VisualCache();

            drawnMaps[map] = cache;
        }

        // Protect against nested refresh calls.

        if (cache.refreshing)
        {
            cache.pending = true;

            return;
        }

        cache.refreshing = true;

        try
        {
            do
            {
                cache.pending = false;

                RefreshMap(
                    manager,
                    map,
                    cache
                );
            }
            while (cache.pending);
        }
        finally
        {
            cache.refreshing = false;
        }
    }

    private static void RefreshMap(
        BattleManagerScr manager,
        Tilemap map,
        VisualCache cache)
    {
        cache.buffer.Clear();

        // Collect the current visual state.

        if (!manager.battleOver)
        {
            foreach (ChapterReactionScr item in instances)
            {
                if (item == null ||
                    item.battle != manager ||
                    item.reactionMap != map)
                    continue;

                item.CollectVisuals(cache.buffer);
            }
        }

        // Remove cells that are no longer visible.

        foreach (var pair in cache.drawn)
        {
            if (cache.buffer.ContainsKey(pair.Key))
                continue;

            map.SetTileFlags(
                pair.Key,
                TileFlags.None
            );

            map.SetColor(
                pair.Key,
                Color.white
            );

            map.SetTile(
                pair.Key,
                null
            );
        }

        // Update only new or changed cells.

        foreach (var pair in cache.buffer)
        {
            Vector3Int cell = pair.Key;

            VisualCell current = pair.Value;

            bool existed =
                cache.drawn.TryGetValue(
                    cell,
                    out VisualCell previous
                );

            bool tileChanged =
                !existed ||
                previous.tile != current.tile;

            bool colorChanged =
                !existed ||
                previous.color != current.color;

            if (!tileChanged && !colorChanged)
                continue;

            if (tileChanged)
            {
                map.SetTile(
                    cell,
                    current.tile
                );
            }

            map.SetTileFlags(
                cell,
                TileFlags.None
            );

            map.SetColor(
                cell,
                current.color
            );
        }

        // Swap buffers instead of allocating new ones.

        Dictionary<Vector3Int, VisualCell> previousBuffer =
            cache.drawn;

        cache.drawn = cache.buffer;
        cache.buffer = previousBuffer;

        cache.buffer.Clear();
    }

    // ==================================================
    // STATIC RESOURCE CLEANUP
    // ==================================================

    public static void ReleaseVisualization(
        BattleManagerScr manager)
    {
        if (manager == null ||
            manager.reactionmap == null)
            return;

        Tilemap map = manager.reactionmap;

        if (!drawnMaps.TryGetValue(
                map,
                out VisualCache cache))
            return;

        foreach (var pair in cache.drawn)
        {
            map.SetTileFlags(
                pair.Key,
                TileFlags.None
            );

            map.SetColor(
                pair.Key,
                Color.white
            );

            map.SetTile(
                pair.Key,
                null
            );
        }

        drawnMaps.Remove(map);
    }

    [RuntimeInitializeOnLoadMethod(
        RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticResources()
    {
        instances.Clear();
        drawnMaps.Clear();

        nextReactionSourceId = 0;
    }
}