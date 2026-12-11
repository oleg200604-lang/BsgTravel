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
    public int currentTeamTurn = 0;
    public int selectedChapter = -1;
    public Command currentCommand = Command.None;
    private ChapterMoveScr selected;
    public ChapterMoveScr SelectedChapter => selected; // для UI
    private ChapterAttackScr selectedAttack;
    private ChapterCyberneticScr selectedCybernetic;
    public int selectedCyberneticIndex = 0;
    private MouseInput mouseInput;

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

    private void OnClick(InputAction.CallbackContext ctx)
    {
        // клік по UI (кнопки дій) ігноруємо
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            return;

        Vector2 screenPos = mouseInput.Mouse.MousePos.ReadValue<Vector2>();
        Vector3 world = Camera.main.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, -Camera.main.transform.position.z));

        // 1) клік по персонажу: вибір
        Collider2D hit = Physics2D.OverlapPoint(world);
        if (hit != null && hit.CompareTag("Chapter") && currentCommand == Command.None)
        {
            ChapterMoveScr chapter = hit.GetComponent<ChapterMoveScr>();
            if (chapter != null)
            {
                for (int i = 0; i < teams[currentTeamTurn].chapter.Count; i++)
                {
                    if (teams[currentTeamTurn].chapter[i] == chapter)
                    {
                        teams[currentTeamTurn].selectedChapterIndex = i;
                        break;
                    }
                }
                if (chapter.IsMoving) return;
                SelectChapter(chapter);
                return;
            }
        }

        if (selected != null && currentCommand == Command.Move)
        {
            Vector3Int cell = tilemap.WorldToCell(world);
            selected.HandleCellClick(cell);
        }
        else if (selectedAttack != null && currentCommand == Command.Attack)
        {
            Vector3Int cell = tilemap.WorldToCell(world);
            selectedAttack.HandleAttackFinished(cell);
        }
        else if (selectedCybernetic != null && currentCommand == Command.Abilities)
        {
            Vector3Int cell = tilemap.WorldToCell(world);
            selectedCybernetic.HandleCyberneticFinished(cell);
        }
    }

    private void SelectChapter(ChapterMoveScr chapter)
    {
        bool same = selected == chapter;
        DeselectCurrent();

        if (!same)
        {
            selected = chapter;
            selectedAttack = chapter.GetComponent<ChapterAttackScr>();
            selectedCybernetic = chapter.GetComponent<ChapterCyberneticScr>();
            selected.Select();
        }
    }

    private void DeselectCurrent()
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
    public void CommandMove() { SetCommand(Command.Move); }
    public void CommandAttack() { SetCommand(Command.Attack); }
    public void CommandAbilities() { SetCommand(Command.Abilities); }
    public void CommandCybernetic(int index) { selectedCyberneticIndex = index; SetCommand(Command.Abilities); }
    public void CommandCancel() { SetCommand(Command.None); }

    private void SetCommand(Command cmd)
    {
        if (selected == null) return;

        selected.CancelMove();
        selectedAttack.CancelAttack();
        if (selectedCybernetic != null) selectedCybernetic.CancelCybernetic();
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
                if (selectedCybernetic != null) selectedCybernetic.StartCybernetic(selectedCyberneticIndex);
                break;
        }
    }

    private void HandleMoveFinished(ChapterMoveScr chapter)
    {
        if (selected == chapter)
        {
            selected = null;
            selectedAttack = null;
            selectedCybernetic = null;
            currentCommand = Command.None;
        }
    }
}