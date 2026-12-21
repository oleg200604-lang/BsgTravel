using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Tilemaps;
using System.Collections.Generic;

public enum Command { None, Move, Attack, Abilities }

public class BattleManagerScr : MonoBehaviour
{
    public Tilemap tilemap;
    public Tilemap solidmap;
    public Tilemap highlightmap;
    public Tile[] tiles; // 0 - фінальна точка, 1 - доступні клітинки, 2 - шлях
    public List<TeamScr> teams; 
    public ProgressManagerScr progressManager;
    public int playerTeam = 0;

    public bool battleOver = false;

    public int currentTeamTurn =>
        progressManager.CurrentTeamTurn;

    public bool IsPlayerTurn =>
        currentTeamTurn == playerTeam;
    public Command currentCommand = Command.None;
    private ChapterMoveScr selected;
    public ChapterMoveScr SelectedChapter => selected; // для UI
    private ChapterAttackScr selectedAttack;
    private ChapterCyberneticScr selectedCybernetic;
    public int selectedCyberneticIndex = 0;
    private MouseInput mouseInput;
    public bool IsAnyChapterMoving()
    {
        foreach (var team in teams)
        {
            foreach (var chapter in team.chapter)
            {
                if (chapter != null && chapter.IsMoving)
                    return true;
            }
        }

        return false;
    }

    public bool CanControlChapter(ChapterMoveScr chapter)
    {
        if (battleOver || chapter == null)
            return false;

        if (currentTeamTurn < 0 ||
            currentTeamTurn >= teams.Count)
            return false;

        if (!teams[currentTeamTurn].chapter.Contains(chapter))
            return false;

        ChapterScr chapterScr = chapter.GetComponent<ChapterScr>();

        return !chapter.IsMoving &&
               !chapterScr.isStan &&
               chapterScr.health > 0;
    }

    private void OnClick(InputAction.CallbackContext ctx)
    {
        if (battleOver || !IsPlayerTurn) return;
        if (IsAnyChapterMoving()) return;

        if (EventSystem.current != null &&
            EventSystem.current.IsPointerOverGameObject())
            return;

        Vector2 screenPos =
            mouseInput.Mouse.MousePos.ReadValue<Vector2>();

        Vector3 world = Camera.main.ScreenToWorldPoint(
            new Vector3(
                screenPos.x,
                screenPos.y,
                -Camera.main.transform.position.z
            )
        );

        Collider2D hit = Physics2D.OverlapPoint(world);

        if (hit != null &&
            hit.CompareTag("Chapter") &&
            currentCommand == Command.None)
        {
            ChapterMoveScr chapter =
                hit.GetComponent<ChapterMoveScr>();

            if (chapter != null)
            {
                SelectChapter(chapter);
                return;
            }
        }

        HandleCellClick(tilemap.WorldToCell(world));
    }

    public void HandleCellClick(Vector3Int cell)
    {
        if (!CanControlChapter(selected)) return;
        if (IsAnyChapterMoving()) return;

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
                    selectedCybernetic.HandleCyberneticFinished(cell);
                break;
        }
    }


    void Awake()
    {
        mouseInput = new MouseInput();

        foreach (var team in teams)
            foreach (var chapter in team.chapter)
            {
                chapter.Initialize(tilemap, solidmap, highlightmap, tiles, this);
                chapter.GetComponent<ChapterAttackScr>().Initialize(tilemap, this);
                ChapterCyberneticScr cybernetic = chapter.GetComponent<ChapterCyberneticScr>();
                if (cybernetic != null) cybernetic.Initialize(tilemap, this);
                chapter.OnMoveFinished += HandleMoveFinished;
            }
    }

    void OnEnable()
    {
        mouseInput.Enable();
        mouseInput.Mouse.MouseClick.performed += OnClick;
    }

    void OnDisable()
    {
        mouseInput.Mouse.MouseClick.performed -= OnClick;
        mouseInput.Disable();
    }


    public void SelectChapter(ChapterMoveScr chapter)
    {
        if (battleOver || chapter == null) return;
        if (IsAnyChapterMoving()) return;

        bool same = selected == chapter;

        DeselectCurrent();

        if (same) return;

        selected = chapter;

        selectedAttack =
            chapter.GetComponent<ChapterAttackScr>();

        selectedCybernetic =
            chapter.GetComponent<ChapterCyberneticScr>();

        selected.Select();
    }

    public void DeselectCurrent()
    {
        if (selected != null)
            selected.Deselect();

        if (selectedAttack != null)
            selectedAttack.CancelAttack();

        if (selectedCybernetic != null)
            selectedCybernetic.CancelCybernetic();

        selected = null;
        selectedAttack = null;
        selectedCybernetic = null;

        currentCommand = Command.None;
    }

    // чи стоїть на клітинці хтось, крім ignore
    public bool IsCellOccupied(Vector3Int cell, ChapterMoveScr ignore)
    {
        foreach (var team in teams)
            foreach (var chapter in team.chapter)
            {
                if (chapter == ignore) continue;
                if (chapter.CurrentCell == cell) return true;
            }
        return false;
    }

    // ---- Викликай з кнопок UI (OnClick) ----
    public void CommandMove() 
    { 
        SetCommand(Command.Move); 
    }
    public void CommandAttack() { SetCommand(Command.Attack); }
    public void CommandAbilities() { SetCommand(Command.Abilities); }
    public void CommandCybernetic(int index) { selectedCyberneticIndex = index; SetCommand(Command.Abilities); }
    public void CommandCancel() { SetCommand(Command.None); }

    private void SetCommand(Command cmd)
    {
        if (selected == null) return;

        if (cmd != Command.None)
        {
            if (!CanControlChapter(selected)) return;
            if (IsAnyChapterMoving()) return;

            ChapterScr chapterScr =
                selected.GetComponent<ChapterScr>();

            if (chapterScr.initiative <= 0) return;
        }

        selected.CancelMove();
        selectedAttack.CancelAttack();

        if (selectedCybernetic != null)
            selectedCybernetic.CancelCybernetic();

        if (currentCommand != cmd)
        {

            currentCommand = cmd;
            
        }
        else
        {
            currentCommand = Command.None;
        }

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
                    selectedCybernetic.StartCybernetic(
                        selectedCyberneticIndex
                    );
                break;
        }
    }
    public void FinishAction()
    {
        if (selected == null) return;

        ChapterScr chapterScr =
            selected.GetComponent<ChapterScr>();

        if (chapterScr.initiative <= 0 ||
            chapterScr.health <= 0 ||
            chapterScr.isStan)
        {
            DeselectCurrent();
            return;
        }

        SetCommand(Command.None);
    }
    private void HandleMoveFinished(ChapterMoveScr chapter)
    {
        if (selected != chapter) return;

        FinishAction();
    }
}