using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Tilemaps;
using System.Collections.Generic;

public enum Command
{
    None,
    Move,
    Attack,
    Abilities,
    Reaction
}

public class BattleManagerScr : MonoBehaviour
{
    [Header("Global Rules")]
    public BattleRulesScr rules;
    public BattleRulesScr Rules => rules != null ? rules : BattleRulesScr.Default;

    [Header("Tilemaps")]

    public Tilemap tilemap;
    public Tilemap solidmap;
    public Tilemap highlightmap;

    public Tile[] tiles;

    [Header("Reaction visualization")]

    public Tilemap reactionmap;
    public Tile reactionDirectionTile;
    public Tile reactionZoneTile;

    [Header("Battle")]

    public List<TeamScr> teams;

    public ProgressManagerScr progressManager;

    public int playerTeam = 0;

    public bool battleOver = false;

    [Header("Mission")]

    public int targetEnemyTeam = 1;
    public bool defeatWhenAllCritical = false;

    public event System.Action<bool> OnBattleEnded;

    public int currentTeamTurn =>
        progressManager.CurrentTeamTurn;

    public bool IsPlayerTurn =>
        currentTeamTurn == playerTeam;

    public Command currentCommand = Command.None;

    private ChapterMoveScr selected;

    public ChapterMoveScr SelectedChapter => selected;

    private ChapterAttackScr selectedAttack;
    private ChapterCyberneticScr selectedCybernetic;
    private ChapterReactionScr selectedReaction;

    public int selectedCyberneticIndex;

    private MouseInput mouseInput;

    // ==================================================
    // INITIALIZATION
    // ==================================================

    private void Awake()
    {
        mouseInput = new MouseInput();
        if (rules == null)
            Debug.LogWarning("BattleRules asset is missing; using shared defaults.", this);

        for (int i = 0; i < teams.Count; i++)
        {
            TeamScr team = teams[i];

            if (team == null)
                continue;

            foreach (ChapterMoveScr unit in team.chapter)
            {
                if (unit == null)
                    continue;

                unit.team = team;

                ChapterScr state =
                    unit.GetComponent<ChapterScr>();

                state.InitializeRules(Rules);

                state.canEnterCritical =
                    i == playerTeam;

                state.OnDied += HandleChapterDeath;
                state.OnCritical += HandleChapterCritical;

                unit.Initialize(
                    tilemap,
                    solidmap,
                    highlightmap,
                    tiles,
                    this
                );

                unit.GetComponent<ChapterAttackScr>()
                    .Initialize(tilemap, this);

                ChapterCyberneticScr cybernetic =
                    unit.GetComponent<ChapterCyberneticScr>();

                if (cybernetic != null)
                    cybernetic.Initialize(tilemap, this);

                ChapterReactionScr reaction =
                    unit.GetComponent<ChapterReactionScr>();

                if (reaction != null)
                {
                    reaction.Initialize(
                        this,
                        reactionmap,
                        reactionDirectionTile,
                        reactionZoneTile
                    );
                }

                unit.OnMoveFinished +=
                    HandleMoveFinished;
            }
        }
    }

    private void OnEnable()
    {
        mouseInput.Enable();

        mouseInput.Mouse.MouseClick.performed +=
            OnClick;
    }

    private void OnDisable()
    {
        mouseInput.Mouse.MouseClick.performed -=
            OnClick;

        mouseInput.Disable();
    }

    // ==================================================
    // VALIDATION
    // ==================================================

    public bool IsAnyChapterMoving()
    {
        foreach (TeamScr team in teams)
        {
            if (team == null)
                continue;

            foreach (ChapterMoveScr unit in team.chapter)
            {
                if (unit != null && unit.IsMoving)
                    return true;
            }
        }

        return false;
    }

    public bool CanControlChapter(ChapterMoveScr unit)
    {
        if (battleOver || unit == null)
            return false;

        if (currentTeamTurn < 0 ||
            currentTeamTurn >= teams.Count)
            return false;

        if (!teams[currentTeamTurn].chapter.Contains(unit))
            return false;

        ChapterScr state =
            unit.GetComponent<ChapterScr>();

        return state != null &&
               state.CanAct &&
               !unit.IsMoving;
    }

    // ==================================================
    // INPUT
    // ==================================================

    private void OnClick(
        InputAction.CallbackContext ctx)
    {
        if (battleOver ||
            !IsPlayerTurn ||
            IsAnyChapterMoving())
            return;

        if (EventSystem.current != null &&
            EventSystem.current.IsPointerOverGameObject())
            return;

        if (Camera.main == null)
            return;

        Vector2 screenPos =
            mouseInput.Mouse.MousePos.ReadValue<Vector2>();

        Vector3 world =
            Camera.main.ScreenToWorldPoint(
                new Vector3(
                    screenPos.x,
                    screenPos.y,
                    -Camera.main.transform.position.z
                )
            );

        Collider2D hit =
            Physics2D.OverlapPoint(world);

        if (hit != null &&
            hit.CompareTag("Chapter") &&
            currentCommand == Command.None)
        {
            ChapterMoveScr unit =
                hit.GetComponent<ChapterMoveScr>();

            if (unit != null)
            {
                SelectChapter(unit);
                return;
            }
        }

        HandleCellClick(
            tilemap.WorldToCell(world)
        );
    }

    public void HandleCellClick(Vector3Int cell)
    {
        if (!CanControlChapter(selected) ||
            IsAnyChapterMoving())
            return;

        cell.z = 0;

        switch (currentCommand)
        {
            case Command.Move:

                selected.HandleCellClick(cell);
                break;

            case Command.Attack:

                selectedAttack.HandleAttackFinished(cell);
                break;

            case Command.Abilities:

                if (selectedCybernetic != null)
                {
                    selectedCybernetic
                        .HandleCyberneticFinished(cell);
                }

                break;

            case Command.Reaction:

                if (selectedReaction != null)
                {
                    selectedReaction.HandleCellClick(cell);
                }

                break;
        }
    }

    // ==================================================
    // SELECTION
    // ==================================================

    public void SelectChapter(ChapterMoveScr unit)
    {
        if (battleOver ||
            unit == null ||
            IsAnyChapterMoving())
            return;

        bool same = selected == unit;

        DeselectCurrent();

        if (same)
            return;

        selected = unit;

        selectedAttack =
            unit.GetComponent<ChapterAttackScr>();

        selectedCybernetic =
            unit.GetComponent<ChapterCyberneticScr>();

        selectedReaction =
            unit.GetComponent<ChapterReactionScr>();

        selected.Select();
    }

    public void DeselectCurrent()
    {
        CancelCurrentAiming();

        if (selected != null)
            selected.Deselect();

        selected = null;
        selectedAttack = null;
        selectedCybernetic = null;
        selectedReaction = null;

        currentCommand = Command.None;
    }

    private void CancelCurrentAiming()
    {
        if (selected != null)
            selected.CancelMove();

        if (selectedAttack != null)
            selectedAttack.CancelAttack();

        if (selectedCybernetic != null)
            selectedCybernetic.CancelCybernetic();

        if (selectedReaction != null)
            selectedReaction.CancelAiming();
    }

    // ==================================================
    // COMMANDS
    // ==================================================

    public void CommandMove()
    {
        SetCommand(Command.Move);
    }

    public void CommandAttack()
    {
        SetCommand(Command.Attack);
    }

    public void CommandAbilities()
    {
        SetCommand(Command.Abilities);
    }

    public void CommandCybernetic(int index)
    {
        selectedCyberneticIndex = index;

        // Allow switching between cybernetic items.
        if (currentCommand == Command.Abilities)
            currentCommand = Command.None;

        SetCommand(Command.Abilities);
    }

    public void CommandReaction()
    {
        SetCommand(Command.Reaction);
    }

    public void CommandCancel()
    {
        SetCommand(Command.None);
    }

    public void CommandCancelReaction()
    {
        if (selectedReaction == null ||
            !CanControlChapter(selected))
            return;

        selectedReaction.CancelReaction();

        CommandCancel();
    }

    private void SetCommand(Command cmd)
    {
        if (selected == null)
            return;

        if (cmd != Command.None)
        {
            if (!CanControlChapter(selected) ||
                IsAnyChapterMoving())
                return;

            ChapterScr state =
                selected.GetComponent<ChapterScr>();

            if (state.initiative <= 0)
                return;
        }

        Command previous = currentCommand;

        CancelCurrentAiming();

        if (cmd == Command.None ||
            previous == cmd)
        {
            currentCommand = Command.None;

            return;
        }

        currentCommand = cmd;

        switch (cmd)
        {
            case Command.Move:

                selected.StartMove();
                break;

            case Command.Attack:

                selectedAttack.StartAttack();
                break;

            case Command.Abilities:

                if (selectedCybernetic != null)
                {
                    selectedCybernetic.StartCybernetic(
                        selectedCyberneticIndex
                    );
                }
                else
                {
                    currentCommand = Command.None;
                }

                break;

            case Command.Reaction:

                if (selectedReaction != null)
                {
                    selectedReaction.StartReaction();
                }
                else
                {
                    currentCommand = Command.None;
                }

                break;
        }
    }

    // ==================================================
    // ACTION COMPLETION
    // ==================================================

    public void FinishAction()
    {
        if (selected == null)
            return;

        ChapterScr state =
            selected.GetComponent<ChapterScr>();

        if (battleOver ||
            state.initiative <= 0 ||
            !state.CanAct)
        {
            DeselectCurrent();
            return;
        }

        SetCommand(Command.None);
    }

    private void HandleMoveFinished(
        ChapterMoveScr unit)
    {
        if (selected == unit)
            FinishAction();
    }

    // ==================================================
    // OCCUPANCY
    // ==================================================

    public bool IsCellOccupied(
        Vector3Int cell,
        ChapterMoveScr ignore)
    {
        foreach (TeamScr team in teams)
        {
            if (team == null)
                continue;

            foreach (ChapterMoveScr unit in team.chapter)
            {
                if (unit == null ||
                    unit == ignore ||
                    !unit.gameObject.activeInHierarchy)
                    continue;

                ChapterScr state =
                    unit.GetComponent<ChapterScr>();

                if (state != null && state.IsDead)
                    continue;

                if (unit.CurrentCell == cell)
                    return true;
            }
        }

        return false;
    }

    // ==================================================
    // CRITICAL / DEATH
    // ==================================================

    private void HandleChapterCritical(ChapterScr state)
    {
        ChapterMoveScr unit =
            state.GetComponent<ChapterMoveScr>();

        if (unit == null)
            return;

        unit.StopMovement();

        if (selected == unit)
            DeselectCurrent();

        ChapterReactionScr reaction =
            unit.GetComponent<ChapterReactionScr>();

        if (reaction != null)
            reaction.CancelReaction();

        CheckBattleResult();
    }

    private void HandleChapterDeath(ChapterScr state)
    {
        ChapterMoveScr unit =
            state.GetComponent<ChapterMoveScr>();

        if (unit == null)
            return;

        if (selected == unit)
            DeselectCurrent();

        unit.StopMovement();

        ChapterReactionScr reaction =
            unit.GetComponent<ChapterReactionScr>();

        if (reaction != null)
            reaction.CancelReaction();

        // Keep team lists stable during turn iteration.
        // Dead units are excluded from occupancy.
        unit.gameObject.SetActive(false);

        CheckBattleResult();

        ChapterReactionScr.RefreshAllZones(this);
    }

    // ==================================================
    // MISSION
    // ==================================================

    private int CountUnits(
        int teamIndex,
        bool excludeCritical)
    {
        if (teamIndex < 0 ||
            teamIndex >= teams.Count ||
            teams[teamIndex] == null)
            return 0;

        int count = 0;

        foreach (ChapterMoveScr unit in
                 teams[teamIndex].chapter)
        {
            if (unit == null)
                continue;

            ChapterScr state =
                unit.GetComponent<ChapterScr>();

            if (state == null || state.IsDead)
                continue;

            if (excludeCritical && state.IsCritical)
                continue;

            count++;
        }

        return count;
    }

    public void CheckBattleResult()
    {
        if (battleOver ||
            playerTeam < 0 ||
            playerTeam >= teams.Count)
            return;

        if (CountUnits(
                playerTeam,
                defeatWhenAllCritical) == 0)
        {
            EndBattle(false);
            return;
        }

        if (targetEnemyTeam < 0 ||
            targetEnemyTeam >= teams.Count ||
            targetEnemyTeam == playerTeam)
            return;

        if (CountUnits(targetEnemyTeam, false) == 0)
            EndBattle(true);
    }

    public void EndBattle(bool victory)
    {
        if (battleOver)
            return;

        battleOver = true;

        DeselectCurrent();

        ChapterReactionScr.RefreshAllZones(this);

        OnBattleEnded?.Invoke(victory);

        Debug.Log(
            victory
                ? "MISSION COMPLETE"
                : "MISSION FAILED"
        );
    }
}