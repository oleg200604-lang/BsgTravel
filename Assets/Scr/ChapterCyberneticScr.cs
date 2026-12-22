using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

[RequireComponent(typeof(ChapterScr))]
[RequireComponent(typeof(ChapterMoveScr))]
[RequireComponent(typeof(ChapterAttackScr))]
public class ChapterCyberneticScr : MonoBehaviour
{
    // ==================================================
    // REFERENCES
    // ==================================================

    private ChapterScr chaper;
    private ChapterMoveScr moveScr;
    private ChapterAttackScr attackScr;

    private BattleManagerScr battle;
    private Tilemap tilemap;

    // ==================================================
    // STATE
    // ==================================================

    private bool aimingCybernetic;

    private int selectedIndex = -1;

    private CyberneticsData activeItem;

    public bool IsAiming => aimingCybernetic;

    // ==================================================
    // INITIALIZATION
    // ==================================================

    public void Initialize(
        Tilemap tilemaps,
        BattleManagerScr manager)
    {
        tilemap = tilemaps;
        battle = manager;

        chaper = GetComponent<ChapterScr>();
        moveScr = GetComponent<ChapterMoveScr>();

        if (attackScr != null)
            attackScr.OnFired -= HandleAttackFired;

        attackScr = GetComponent<ChapterAttackScr>();

        attackScr.OnFired += HandleAttackFired;
    }

    private void Start()
    {
        chaper = GetComponent<ChapterScr>();

        chaper.InitializeCharacter();
    }

    private void OnDestroy()
    {
        if (attackScr != null)
            attackScr.OnFired -= HandleAttackFired;
    }

    // ==================================================
    // VALIDATION
    // ==================================================

    private CyberneticsData GetItem(int index)
    {
        if (chaper == null)
            return null;

        var items = chaper.cybernetics.cyberneticsitems;

        if (items == null ||
            index < 0 ||
            index >= items.Count)
            return null;

        return items[index];
    }

    public bool CanUse(int index)
    {
        CyberneticsData item = GetItem(index);

        if (item == null ||
            item.cyberneticsType == CyberneticsType.passive)
            return false;

        if (!chaper.CanAct ||
            chaper.IsRadioSuppressed)
            return false;

        return HasHeating(item);
    }

    private bool CanControl()
    {
        return battle != null &&
               moveScr != null &&
               !moveScr.IsMoving &&
               battle.SelectedChapter == moveScr &&
               battle.CanControlChapter(moveScr);
    }

    private bool HasHeating(CyberneticsData item)
    {
        return item != null &&
               chaper.CanAddHeating(item.heating);
    }

    // ==================================================
    // START CYBERNETIC
    // ==================================================

    public void StartCybernetic(int index)
    {
        if (!CanControl())
            return;

        CancelCybernetic();

        if (!CanUse(index))
        {
            battle.CommandCancel();

            return;
        }

        CyberneticsData item = GetItem(index);

        selectedIndex = index;

        switch (item.cyberneticsType)
        {
            case CyberneticsType.action:

                if (TryActionCybernetic(chaper, index))
                    battle.FinishAction();
                else
                    battle.CommandCancel();

                break;

            case CyberneticsType.attack:

                if (item.weapon == null)
                {
                    battle.CommandCancel();

                    return;
                }

                activeItem = item;

                attackScr.StartAttack(item.weapon);

                break;

            case CyberneticsType.support:

                if (item.targetType == TargetType.self)
                {
                    if (TryActionCybernetic(chaper, index))
                        battle.FinishAction();
                    else
                        battle.CommandCancel();
                }
                else
                {
                    aimingCybernetic = true;
                }

                break;

            default:

                battle.CommandCancel();

                break;
        }
    }

    public void CancelCybernetic()
    {
        aimingCybernetic = false;
        selectedIndex = -1;
        activeItem = null;
    }

    // ==================================================
    // TARGET SELECTION
    // ==================================================

    public void HandleCyberneticFinished(
        Vector3Int target)
    {
        if (!CanControl() ||
            !CanUse(selectedIndex))
            return;

        target.z = 0;

        CyberneticsData item = GetItem(selectedIndex);

        if (item.cyberneticsType == CyberneticsType.attack)
        {
            attackScr.HandleAttackFinished(target);

            return;
        }

        if (!aimingCybernetic)
            return;

        ChapterMoveScr targetChapter =
            GetChapterAt(target);

        if (targetChapter == null)
            return;

        ChapterScr targetState =
            targetChapter.GetComponent<ChapterScr>();

        if (!IsValidTarget(targetState, item))
            return;

        if (TryActionCybernetic(
                targetState,
                selectedIndex))
        {
            battle.FinishAction();
        }
    }

    private bool IsValidTarget(
        ChapterScr target,
        CyberneticsData item)
    {
        if (target == null ||
            target.IsDead ||
            item == null)
            return false;

        if (item.cyberneticsType == CyberneticsType.action)
            return target == chaper;

        if (item.targetType == TargetType.self)
            return target == chaper;

        if (item.targetType == TargetType.area)
            return false;

        ChapterMoveScr targetMove =
            target.GetComponent<ChapterMoveScr>();

        if (targetMove == null)
            return false;

        TeamScr ownerTeam = GetTeam(moveScr);
        TeamScr targetTeam = GetTeam(targetMove);

        if (ownerTeam == null || targetTeam == null)
            return false;

        bool ally = ownerTeam == targetTeam;

        if (item.targetType == TargetType.ally && !ally)
            return false;

        if (item.targetType == TargetType.enemy && ally)
            return false;

        Vector3 from = tilemap.GetCellCenterWorld(
            moveScr.CurrentCell
        );

        Vector3 to = tilemap.GetCellCenterWorld(
            targetMove.CurrentCell
        );

        return Vector2.Distance(from, to) <= item.range;
    }

    // ==================================================
    // CYBERNETIC ACTION
    // ==================================================

    public void ActionCybernetic(
        ChapterScr target,
        int index)
    {
        TryActionCybernetic(target, index);
    }

    public bool TryActionCybernetic(
        ChapterScr target,
        int index)
    {
        if (!CanControl() || !CanUse(index))
            return false;

        CyberneticsData item = GetItem(index);

        switch (item.cyberneticsType)
        {
            case CyberneticsType.action:

                return UseEffect(chaper, item);

            case CyberneticsType.support:

                if (!IsValidTarget(target, item))
                    return false;

                return UseEffect(target, item);

            default:

                return false;
        }
    }

    private bool UseEffect(
        ChapterScr target,
        CyberneticsData item)
    {
        if (target == null ||
            item == null ||
            item.effect == null ||
            !chaper.CanAct ||
            chaper.IsRadioSuppressed ||
            !HasHeating(item))
            return false;

        Effect effect = item.effect.Clone();

        effect.source = chaper;

        if (!target.CanReceiveEffect(effect))
            return false;

        // Spend action before applying the effect.
        // Important for Adrenalin and self-stun.
        if (!chaper.SpendInitiative())
            return false;

        if (!chaper.AddHeating(item.heating))
        {
            chaper.initiative++;

            return false;
        }

        target.TryAddEffect(effect);

        return true;
    }

    // ==================================================
    // ATTACK CYBERNETIC
    // ==================================================

    private void HandleAttackFired()
    {
        if (activeItem == null)
            return;

        CyberneticsData item = activeItem;

        activeItem = null;

        // ChapterAttackScr spends initiative.
        // Here we only add cybernetic heating.
        chaper.AddHeating(
            item.heating,
            true
        );
    }

    // ==================================================
    // CUSTOMIZATION
    // ==================================================

    public bool InstallCybernetic(CyberneticsData item)
    {
        if (item == null || chaper == null)
            return false;

        if (!chaper.cybernetics.CanInstallCyberneyic(item))
            return false;

        chaper.cybernetics.InstallCyberneyic(item);

        chaper.ApplyEffect();

        return true;
    }

    // ==================================================
    // TEAM AND TARGET HELPERS
    // ==================================================

    private ChapterMoveScr GetChapterAt(Vector3Int cell)
    {
        foreach (TeamScr team in battle.teams)
        {
            if (team == null)
                continue;

            foreach (ChapterMoveScr chapter in team.chapter)
            {
                if (chapter == null ||
                    chapter.CurrentCell != cell)
                    continue;

                ChapterScr state =
                    chapter.GetComponent<ChapterScr>();

                if (state != null && !state.IsDead)
                    return chapter;
            }
        }

        return null;
    }

    private TeamScr GetTeam(ChapterMoveScr chapter)
    {
        foreach (TeamScr team in battle.teams)
        {
            if (team != null &&
                team.chapter.Contains(chapter))
                return team;
        }

        return null;
    }
}

// ======================================================
// CYBERNETIC NETWORK
// ======================================================

[Serializable]
public class Cybernetics
{
    public int heating = 0;
    public int heatingMax = 3;

    public int cooling = 1;
    public int electricity = 5;

    public List<CyberneticsData> cyberneticsitems =
        new List<CyberneticsData>();

    [NonSerialized]
    private bool initialized;

    // ==================================================
    // INITIALIZATION
    // ==================================================

    public void SystemCyberneyic()
    {
        if (initialized)
            return;

        initialized = true;

        if (cyberneticsitems == null)
        {
            cyberneticsitems =
                new List<CyberneticsData>();
        }

        foreach (CyberneticsData item in cyberneticsitems)
        {
            if (item == null)
                continue;

            heatingMax += item.heatingMax;
            cooling += item.cooling;
            electricity += item.electricity;
        }
    }

    // ==================================================
    // INSTALLATION
    // ==================================================

    public bool CanInstallCyberneyic(
        CyberneticsData item)
    {
        if (item == null)
            return false;

        SystemCyberneyic();

        return electricity + item.electricity >= 0;
    }

    public void InstallCyberneyic(
        CyberneticsData item)
    {
        if (!CanInstallCyberneyic(item))
            return;

        cyberneticsitems.Add(item);

        heatingMax += item.heatingMax;
        cooling += item.cooling;
        electricity += item.electricity;
    }

    // ==================================================
    // LEGACY COOLING API
    // ==================================================

    public void CoolingSystemCyberneyic()
    {
        heating = Mathf.Max(
            0,
            heating - Mathf.Max(0, cooling)
        );
    }

    // ==================================================
    // PASSIVE BONUSES
    // ==================================================

    public void PassiveSystemCyberneyic(State bonus)
    {
        if (bonus == null ||
            cyberneticsitems == null)
            return;

        foreach (CyberneticsData item in cyberneticsitems)
        {
            if (item == null ||
                item.cyberneticsType != CyberneticsType.passive ||
                item.cybernaticState == null)
                continue;

            bonus.speed += item.cybernaticState.speed;

            bonus.precision +=
                item.cybernaticState.precision;

            bonus.health += item.cybernaticState.health;

            bonus.initiative +=
                item.cybernaticState.initiative;
        }
    }
}