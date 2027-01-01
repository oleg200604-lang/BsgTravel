using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Tilemaps;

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
    [Header("Fog of War")]

    public Tilemap fogmap;

    public TileBase fogTile;

    [Range(0f, 1f)]
    public float fogAlpha = 0.55f;

    public BattleVisionScr Vision { get; } =
        new BattleVisionScr();
    [Header("Map Definitions")]

    public List<CellData> cellDefinitions =
    new List<CellData>();

    public BattleMapScr Map { get; } =
        new BattleMapScr();

    [Header("Global Rules")]

    public BattleRulesScr rules;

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
    public BattleRegistryScr Registry { get; } =  new BattleRegistryScr();

    public int selectedCyberneticIndex;

    private MouseInput mouseInput;

    private readonly HashSet<ChapterMoveScr> initializedChapters =
        new HashSet<ChapterMoveScr>();

    // ==================================================
    // INITIALIZATION
    // ==================================================

    private void Awake()
    {
        if (rules == null)
        {
            Debug.LogError(
                "BattleRules is not assigned!",
                this
            );

            enabled = false;

            return;
        }

        if (tilemap == null)
        {
            Debug.LogError(
                "Tilemap is not assigned!",
                this
            );

            enabled = false;

            return;
        }

        mouseInput = new MouseInput();

        Map.Initialize(
            tilemap,
            solidmap,
            cellDefinitions
        );

        InitializeTeams();

        Vision.Initialize(
            this,
            fogmap,
            fogTile,
            fogAlpha
        );

        Map.OnCellChanged += HandleMapChanged;
    }

    private void Start()
    {
        foreach (var unit in Registry.Units)
        {
            if (unit.State != null)
                unit.State.InitializeCharacter();
        }

        Vision.Invalidate();

        Vision.Refresh();
    }
    private void LateUpdate()
    {
        if (battleOver)
            return;

        Vision.Refresh();
    }
    private void InitializeTeams()
    {
        for (int i = 0; i < teams.Count; i++)
        {
            TeamScr team = teams[i];

            if (team == null || team.chapter == null)
                continue;

            foreach (ChapterMoveScr unit in team.chapter)
            {
                InitializeChapter(unit, i);
            }
        }
    }
    private void HandleMapChanged(Vector3Int cell)
    {
        if (battleOver)
            return;

        Vision.Invalidate();

        Vision.Refresh();

        ChapterReactionScr.RefreshAllZones(this);
    }
    public void InitializeChapter(ChapterMoveScr unit, int teamIndex)
    {
        if (unit == null ||
            rules == null ||
            teamIndex < 0 ||
            teamIndex >= teams.Count)
            return;

        TeamScr team = teams[teamIndex];

        if (team == null)
            return;

        if (initializedChapters.Contains(unit))
            return;

        ChapterScr state =
            unit.GetComponent<ChapterScr>();

        ChapterAttackScr attack =
            unit.GetComponent<ChapterAttackScr>();

        ChapterCyberneticScr cybernetic =
            unit.GetComponent<ChapterCyberneticScr>();

        ChapterReactionScr reaction =
            unit.GetComponent<ChapterReactionScr>();

        if (state == null || attack == null)
        {
            Debug.LogError(
                $"Missing required components: {unit.name}",
                unit
            );

            return;
        }

        // ==============================================
        // TEAM
        // ==============================================

        unit.team = team;

        state.canEnterCritical =
            teamIndex == playerTeam;

        // ==============================================
        // GLOBAL RULES
        // ==============================================

        state.InitializeRules(rules);

        // ==============================================
        // MOVEMENT
        // ==============================================

        unit.Initialize(
            tilemap,
            solidmap,
            highlightmap,
            tiles,
            this
        );

        // ==============================================
        // REGISTRY
        // ==============================================

        if (!Registry.Register(
                unit,
                team,
                teamIndex))
        {
            Debug.LogError(
                $"Failed to register unit: {unit.name}",
                unit
            );

            return;
        }

        // ==============================================
        // EVENTS
        // ==============================================

        state.OnDied += HandleChapterDeath;
        state.OnCritical += HandleChapterCritical;

        unit.OnMoveFinished += HandleMoveFinished;

        // ==============================================
        // ATTACK
        // ==============================================

        attack.Initialize(
            tilemap,
            this
        );

        // ==============================================
        // CYBERNETICS
        // ==============================================

        if (cybernetic != null)
        {
            cybernetic.Initialize(
                tilemap,
                this
            );
        }

        // ==============================================
        // REACTION
        // ==============================================

        if (reaction != null)
        {
            reaction.Initialize(
                this,
                reactionmap,
                reactionDirectionTile,
                reactionZoneTile
            );
        }

        initializedChapters.Add(unit);
    }

    // ==================================================
    // INPUT LIFECYCLE
    // ==================================================

    private void OnEnable()
    {
        if (mouseInput == null)
            return;

        mouseInput.Enable();

        mouseInput.Mouse.MouseClick.performed +=
            OnClick;
    }

    private void OnDisable()
    {
        if (mouseInput == null)
            return;

        mouseInput.Mouse.MouseClick.performed -=
            OnClick;

        mouseInput.Disable();
    }
    public bool BuildCell(
    Vector3Int cell,
    CellData data)
    {
        if (battleOver ||
            data == null ||
            Registry.IsCellOccupied(cell))
            return false;

        return Map.BuildCell(
            cell,
            data
        );
    }
    private void OnDestroy()
    {
        Vision.Dispose();

        Map.OnCellChanged -= HandleMapChanged;

        Map.Clear();

        Registry.Clear();

        ChapterReactionScr.ReleaseVisualization(this);

        foreach (ChapterMoveScr unit in initializedChapters)
        {
            if (unit == null)
                continue;

            unit.OnMoveFinished -= HandleMoveFinished;

            ChapterScr state =
                unit.GetComponent<ChapterScr>();

            if (state != null)
            {
                state.OnDied -= HandleChapterDeath;

                state.OnCritical -= HandleChapterCritical;
            }
        }

        initializedChapters.Clear();

        if (mouseInput != null)
        {
            mouseInput.Dispose();

            mouseInput = null;
        }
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

        int teamIndex = Registry.GetTeamIndex(unit);

        if (teamIndex < 0)
            return;

        if (teamIndex != playerTeam)
        {
            if (Vision.GetPlayerVisibility(unit.CurrentCell) !=
                BattleVisionScr.Visibility.Visible)
                return;
        }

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
    ChapterMoveScr ignore = null)
    {
        return Registry.IsCellOccupied(
            cell,
            ignore
        );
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

        Registry.Unregister(unit);

        if (selected == unit)
            DeselectCurrent();

        unit.StopMovement();

        ChapterReactionScr reaction =
            unit.GetComponent<ChapterReactionScr>();

        if (reaction != null)
            reaction.CancelReaction();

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
        return excludeCritical
            ? Registry.CountCombatants(teamIndex)
            : Registry.CountAlive(teamIndex);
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