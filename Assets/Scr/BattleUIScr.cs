using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class BattleUIScr : MonoBehaviour
{
    public BattleManagerScr battleManager;

    public int playerTeam => battleManager.playerTeam;

    [Header("Керування ходом")]
    public Button endTurnButton;
    public TMP_Text textTurn;

    [Header("Кнопки команд")]
    public Button moveButton;
    public Button attackButton;

    [Header("Панелі")]
    public GameObject panelInfo;
    public GameObject panelControl;
    public GameObject cyberneticConrol;

    [Header("Інфо панель")]
    public TMP_Text textName;
    public TMP_Text textHealth;
    public Image healthFill;
    public Image[] actionSquares;
    public TMP_Text textHeating;
    public Image heatingFill;

    public Color actionFree =
        new Color32(0x00, 0xBF, 0xFE, 0xFF);

    public Color actionUsed =
        new Color32(0x0D, 0x00, 0x34, 0xFF);

    [Header("Панель дій")]
    public GameObject cyberneticButtonTemplate;
    public float buttonWidth = 200f;

    [Header("Налаштування дій")]
    public string reactionName = "Reaction";
    public string cancelReactionName = "Cancel Reaction";

    public bool showActionCost = false;
    public bool closeAfterActionSelection = true;
    public bool showUnavailableActions = true;

    // ==================================================
    // ACTION MENU STATE
    // ==================================================

    private bool actionsOpen;

    private ChapterMoveScr lastSelected;

    private enum ActionType
    {
        Reaction,
        Cybernetic
    }

    private class ActionEntry
    {
        public GameObject gameObject;
        public Button button;
        public TMP_Text label;

        public ActionType type;

        public int cyberneticIndex;
        public string actionName;
    }

    private readonly List<ActionEntry> actionEntries =
        new List<ActionEntry>();

    // ==================================================
    // INITIALIZATION
    // ==================================================

    private void Start()
    {
        SetPanelActive(panelInfo, false);
        SetPanelActive(panelControl, false);
        SetPanelActive(cyberneticConrol, false);
        SetPanelActive(cyberneticButtonTemplate, false);
    }

    private void Update()
    {
        if (battleManager == null)
            return;

        RefreshTurn();

        ChapterMoveScr selected =
            battleManager.SelectedChapter;

        if (selected != lastSelected)
        {
            actionsOpen = false;

            ClearActionButtons();

            lastSelected = selected;
        }

        if (selected == null)
        {
            SetPanelActive(panelInfo, false);
            SetPanelActive(panelControl, false);
            SetPanelActive(cyberneticConrol, false);

            return;
        }

        ChapterScr chapter =
            selected.GetComponent<ChapterScr>();

        if (chapter == null)
            return;

        SetPanelActive(panelInfo, true);

        RefreshInfo(chapter);

        bool canControl =
            CanControlSelected(selected);

        if (!canControl)
            actionsOpen = false;

        SetPanelActive(
            panelControl,
            canControl && !actionsOpen
        );

        SetPanelActive(
            cyberneticConrol,
            canControl && actionsOpen
        );

        if (moveButton != null)
        {
            moveButton.interactable =
                canControl &&
                chapter.initiative > 0;
        }

        if (attackButton != null)
        {
            attackButton.interactable =
                canControl &&
                chapter.weapon != null &&
                chapter.initiative >= Mathf.Max(
                    1,
                    chapter.weapon.actionCost
                );
        }

        if (canControl && actionsOpen)
        {
            RefreshActionButtons(chapter);
        }
    }

    // ==================================================
    // TURN CONTROL
    // ==================================================

    public void EndTurn()
    {
        if (battleManager == null ||
            !battleManager.IsPlayerTurn ||
            battleManager.battleOver ||
            battleManager.IsAnyChapterMoving())
            return;

        actionsOpen = false;

        battleManager.CommandCancel();

        battleManager.progressManager.NextTurn();
    }

    private void RefreshTurn()
    {
        bool playerTurn =
            battleManager.IsPlayerTurn;

        if (endTurnButton != null)
        {
            endTurnButton.interactable =
                playerTurn &&
                !battleManager.battleOver &&
                !battleManager.IsAnyChapterMoving();
        }

        if (textTurn != null)
        {
            if (battleManager.battleOver)
            {
                textTurn.text = "BATTLE OVER";
            }
            else
            {
                textTurn.text = playerTurn
                    ? "YOUR TURN"
                    : "ENEMY TURN";
            }
        }
    }

    // ==================================================
    // CONTROL VALIDATION
    // ==================================================

    private bool IsPlayerChapter(
        ChapterMoveScr chapter)
    {
        if (chapter == null ||
            playerTeam < 0 ||
            playerTeam >= battleManager.teams.Count)
            return false;

        TeamScr team =
            battleManager.teams[playerTeam];

        return team != null &&
               team.chapter.Contains(chapter);
    }

    private bool CanControlSelected(
        ChapterMoveScr selected)
    {
        return selected != null &&
               !battleManager.battleOver &&
               IsPlayerChapter(selected) &&
               battleManager.IsPlayerTurn &&
               battleManager.CanControlChapter(selected) &&
               !battleManager.IsAnyChapterMoving();
    }

    // ==================================================
    // CHAPTER INFORMATION
    // ==================================================

    private void RefreshInfo(ChapterScr chapter)
    {
        if (textName != null)
        {
            textName.text =
                chapter.gameObject.name;
        }

        RefreshHealth(chapter);
        RefreshInitiative(chapter);
        RefreshHeating(chapter);
    }

    private void RefreshHealth(ChapterScr chapter)
    {
        int maxHealth = chapter.MaxHealth;

        if (textHealth != null)
        {
            textHealth.text =
                chapter.health + "/" + maxHealth;
        }

        if (healthFill != null)
        {
            healthFill.fillAmount =
                maxHealth > 0
                    ? Mathf.Clamp01(
                        (float)chapter.health /
                        maxHealth
                    )
                    : 0f;
        }
    }

    private void RefreshInitiative(
        ChapterScr chapter)
    {
        if (actionSquares == null)
            return;

        int maxActions = Mathf.Max(
            chapter.MaxInitiative,
            chapter.initiative
        );

        for (int i = 0; i < actionSquares.Length; i++)
        {
            Image square = actionSquares[i];

            if (square == null)
                continue;

            bool active = i < maxActions;

            SetPanelActive(
                square.gameObject,
                active
            );

            if (active)
            {
                square.color =
                    i < chapter.initiative
                        ? actionFree
                        : actionUsed;
            }
        }
    }

    private void RefreshHeating(
        ChapterScr chapter)
    {
        Cybernetics cybernetics =
            chapter.cybernetics;

        if (cybernetics == null)
            return;

        if (textHeating != null)
        {
            textHeating.text =
                cybernetics.heating + "/" +
                cybernetics.heatingMax;
        }

        if (heatingFill != null)
        {
            heatingFill.fillAmount =
                cybernetics.heatingMax > 0
                    ? Mathf.Clamp01(
                        (float)cybernetics.heating /
                        cybernetics.heatingMax
                    )
                    : 0f;
        }
    }

    // ==================================================
    // LEGACY UI CONNECTIONS
    // ==================================================

    // Старі кнопки в Inspector продовжують працювати.

    public void CyberneticControl()
    {
        OpenActionMenu();
    }

    public void CyberneticControlClose()
    {
        CloseActionMenu();
    }

    // ==================================================
    // ACTION MENU CONTROL
    // ==================================================

    public void OpenActionMenu()
    {
        if (battleManager == null)
            return;

        ChapterMoveScr selected =
            battleManager.SelectedChapter;

        if (!CanControlSelected(selected))
            return;

        ChapterScr chapter =
            selected.GetComponent<ChapterScr>();

        if (chapter == null)
            return;

        battleManager.CommandCancel();

        lastSelected = selected;

        actionsOpen = true;

        BuildActionButtons(chapter);

        SetPanelActive(panelControl, false);
        SetPanelActive(cyberneticConrol, true);
    }

    public void CloseActionMenu()
    {
        if (battleManager != null)
            battleManager.CommandCancel();

        HideActionMenu();
    }

    public void ToggleActionMenu()
    {
        if (actionsOpen)
            CloseActionMenu();
        else
            OpenActionMenu();
    }

    // Закриває тільки UI.
    // Не скасовує вибрану бойову дію.

    private void HideActionMenu()
    {
        actionsOpen = false;

        SetPanelActive(cyberneticConrol, false);

        if (battleManager == null)
            return;

        SetPanelActive(
            panelControl,
            CanControlSelected(
                battleManager.SelectedChapter
            )
        );
    }

    // ==================================================
    // BUILD ACTION BUTTONS
    // ==================================================

    private void BuildActionButtons(
        ChapterScr chapter)
    {
        ClearActionButtons();

        if (cyberneticConrol == null ||
            cyberneticButtonTemplate == null)
            return;

        // Загальні дії персонажа.
        AddGeneralActions(chapter);

        // Дії встановленої кібернетики.
        AddCyberneticActions(chapter);

        RefreshActionButtons(chapter);
    }

    // ==================================================
    // GENERAL ACTIONS
    // ==================================================

    private void AddGeneralActions(
        ChapterScr chapter)
    {
        ChapterReactionScr reaction =
            chapter.GetComponent<ChapterReactionScr>();

        if (reaction == null)
            return;

        bool hasReactionWeapon =
            chapter.weapon != null &&
            chapter.weapon.reaction != null &&
            chapter.weapon.reaction.enabled;

        if (hasReactionWeapon || reaction.IsActive)
        {
            CreateActionButton(
                reactionName,
                ActionType.Reaction
            );
        }
    }

    // ==================================================
    // CYBERNETIC ACTIONS
    // ==================================================

    private void AddCyberneticActions(
        ChapterScr chapter)
    {
        if (chapter.cybernetics == null ||
            chapter.cybernetics.cyberneticsitems == null)
            return;

        List<CyberneticsData> items =
            chapter.cybernetics.cyberneticsitems;

        for (int i = 0; i < items.Count; i++)
        {
            CyberneticsData item = items[i];

            if (item == null)
                continue;

            // Пасивна кібернетика не є дією.
            if (item.cyberneticsType ==
                CyberneticsType.passive)
                continue;

            CreateActionButton(
                item.itemName,
                ActionType.Cybernetic,
                i
            );
        }
    }

    // ==================================================
    // CREATE BUTTON
    // ==================================================

    private void CreateActionButton(
        string actionName,
        ActionType type,
        int cyberneticIndex = -1)
    {
        GameObject instance = Instantiate(
            cyberneticButtonTemplate,
            cyberneticConrol.transform
        );

        Button button =
            instance.GetComponent<Button>();

        TMP_Text label =
            instance.GetComponentInChildren<TMP_Text>(
                true
            );

        if (button == null)
        {
            Destroy(instance);
            return;
        }

        ActionEntry entry = new ActionEntry
        {
            gameObject = instance,
            button = button,
            label = label,
            type = type,
            cyberneticIndex = cyberneticIndex,
            actionName = actionName
        };

        // Прибираємо старі виклики шаблону,
        // включно з налаштованими в Inspector.
        button.onClick =
            new Button.ButtonClickedEvent();

        button.onClick.AddListener(
            () => ExecuteAction(entry)
        );

        if (label != null)
            label.text = actionName;

        actionEntries.Add(entry);

        instance.SetActive(true);
    }

    // ==================================================
    // REFRESH ACTION BUTTONS
    // ==================================================

    private void RefreshActionButtons(
        ChapterScr chapter)
    {
        ChapterReactionScr reaction =
            chapter.GetComponent<ChapterReactionScr>();

        ChapterCyberneticScr cybernetic =
            chapter.GetComponent<ChapterCyberneticScr>();

        int visibleButtons = 0;

        foreach (ActionEntry entry in actionEntries)
        {
            if (entry.button == null)
                continue;

            bool available = false;

            string label = entry.actionName;

            switch (entry.type)
            {
                case ActionType.Reaction:

                    available = RefreshReactionButton(
                        chapter,
                        reaction,
                        out label
                    );

                    break;

                case ActionType.Cybernetic:

                    available =
                        cybernetic != null &&
                        cybernetic.CanUse(
                            entry.cyberneticIndex
                        );

                    if (showActionCost)
                        label += " [1 AP]";

                    break;
            }

            entry.button.interactable = available;

            if (entry.label != null &&
                entry.label.text != label)
            {
                entry.label.text = label;
            }

            bool visible =
                available || showUnavailableActions;

            SetPanelActive(
                entry.gameObject,
                visible
            );

            if (visible)
                visibleButtons++;
        }

        ResizeActionPanel(visibleButtons);
    }

    private bool RefreshReactionButton(
        ChapterScr chapter,
        ChapterReactionScr reaction,
        out string label)
    {
        label = reactionName;

        if (reaction == null)
            return false;

        if (reaction.IsActive)
        {
            label = cancelReactionName;

            return CanControlSelected(
                battleManager.SelectedChapter
            );
        }

        WeaponData weapon = chapter.weapon;

        if (weapon == null ||
            weapon.reaction == null ||
            !weapon.reaction.enabled)
            return false;

        if (showActionCost)
        {
            int cost = Mathf.Max(
                1,
                weapon.reaction.actionCost
            );

            label += $" [{cost} AP]";
        }

        return reaction.CanActivate(weapon);
    }

    // ==================================================
    // EXECUTE ACTION
    // ==================================================

    private void ExecuteAction(ActionEntry entry)
    {
        if (entry == null ||
            entry.button == null ||
            !entry.button.interactable)
            return;

        ChapterMoveScr selected =
            battleManager.SelectedChapter;

        if (selected != lastSelected ||
            !CanControlSelected(selected))
            return;

        ChapterScr chapter =
            selected.GetComponent<ChapterScr>();

        if (chapter == null)
            return;

        switch (entry.type)
        {
            case ActionType.Reaction:

                ExecuteReaction(chapter);

                break;

            case ActionType.Cybernetic:

                ExecuteCybernetic(
                    chapter,
                    entry.cyberneticIndex
                );

                break;
        }
    }

    private void ExecuteReaction(
        ChapterScr chapter)
    {
        ChapterReactionScr reaction =
            chapter.GetComponent<ChapterReactionScr>();

        if (reaction == null)
            return;

        if (reaction.IsActive)
        {
            battleManager.CommandCancelReaction();
        }
        else
        {
            if (!reaction.CanActivate(chapter.weapon))
                return;

            battleManager.CommandReaction();
        }

        AfterActionSelected();
    }

    private void ExecuteCybernetic(
        ChapterScr chapter,
        int index)
    {
        ChapterCyberneticScr cybernetic =
            chapter.GetComponent<ChapterCyberneticScr>();

        if (cybernetic == null ||
            !cybernetic.CanUse(index))
            return;

        battleManager.CommandCybernetic(index);

        AfterActionSelected();
    }

    private void AfterActionSelected()
    {
        if (closeAfterActionSelection)
        {
            // Важливо: не викликаємо CommandCancel().
            HideActionMenu();

            return;
        }

        ChapterMoveScr selected =
            battleManager.SelectedChapter;

        if (selected == null)
        {
            HideActionMenu();
            return;
        }

        ChapterScr chapter =
            selected.GetComponent<ChapterScr>();

        if (chapter != null)
            RefreshActionButtons(chapter);
    }

    // ==================================================
    // PANEL SIZE
    // ==================================================

    private void ResizeActionPanel(
        int visibleButtons)
    {
        if (cyberneticConrol == null)
            return;

        RectTransform rect =
            cyberneticConrol.GetComponent<RectTransform>();

        if (rect == null)
            return;

        // +1 — наявна кнопка "Назад".
        float width =
            buttonWidth * (visibleButtons + 1);

        if (!Mathf.Approximately(
                rect.sizeDelta.x,
                width))
        {
            rect.sizeDelta = new Vector2(
                width,
                rect.sizeDelta.y
            );
        }
    }

    // ==================================================
    // CLEANUP
    // ==================================================

    private void ClearActionButtons()
    {
        foreach (ActionEntry entry in actionEntries)
        {
            if (entry.gameObject == null)
                continue;

            entry.gameObject.SetActive(false);

            Destroy(entry.gameObject);
        }

        actionEntries.Clear();
    }

    private void SetPanelActive(
        GameObject panel,
        bool active)
    {
        if (panel != null &&
            panel.activeSelf != active)
        {
            panel.SetActive(active);
        }
    }
}