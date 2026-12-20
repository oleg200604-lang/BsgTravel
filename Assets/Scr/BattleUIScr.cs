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
    public GameObject panelInfo;        // SelectUnitInfo
    public GameObject panelControl;     // SelectUnit
    public GameObject cyberneticConrol; // SelectUnitCybernetic

    [Header("Інфо панель")]
    public TMP_Text textName;
    public TMP_Text textHealth;
    public Image healthFill;
    public Image[] actionSquares;       // максимум 6
    public TMP_Text textHeating;
    public Image heatingFill;
    public Color actionFree = new Color32(0x00, 0xBF, 0xFE, 0xFF); // не використані очки дії
    public Color actionUsed = new Color32(0x0D, 0x00, 0x34, 0xFF); // використані очки дії

    [Header("Панель кібернетики")]
    public GameObject cyberneticButtonTemplate; // CyberneticButton, використовується як шаблон
    public float buttonWidth = 200f;            // +200 до ширини панелі за кожну кнопку

    private bool cyberneticOpen = false;
    private ChapterMoveScr lastSelected;
    private List<GameObject> cyberneticButtons = new List<GameObject>();
    private List<int> cyberneticIndexes = new List<int>(); // індекс в cyberneticsitems для кожної кнопки

    private void Start()
    {
        panelInfo.SetActive(false);
        panelControl.SetActive(false);
        cyberneticConrol.SetActive(false);
        cyberneticButtonTemplate.SetActive(false);
    }
    public void EndTurn()
    {
        if (!battleManager.IsPlayerTurn) return;
        if (battleManager.battleOver) return;

        battleManager.progressManager.NextTurn();
    }
    private void RefreshTurn()
    {
        bool playerTurn = battleManager.IsPlayerTurn;

        if (endTurnButton != null)
        {
            endTurnButton.interactable =
                playerTurn &&
                !battleManager.battleOver &&
                !battleManager.IsAnyChapterMoving();
        }

        if (textTurn != null)
        {
            textTurn.text = playerTurn
                ? "YOUR TURN"
                : "ENEMY TURN";
        }
    }
    private void Update()
    {
        RefreshTurn();

        ChapterMoveScr selected =
            battleManager.SelectedChapter;

        if (selected != lastSelected)
        {
            cyberneticOpen = false;
            lastSelected = selected;
        }

        if (selected == null)
        {
            panelInfo.SetActive(false);
            panelControl.SetActive(false);
            cyberneticConrol.SetActive(false);
            return;
        }

        ChapterScr chapterScr =
            selected.GetComponent<ChapterScr>();

        panelInfo.SetActive(true);
        RefreshInfo(chapterScr);

        bool own = IsPlayerChapter(selected);

        bool canControl =
            own &&
            battleManager.IsPlayerTurn &&
            battleManager.CanControlChapter(selected) &&
            !battleManager.IsAnyChapterMoving();

        panelControl.SetActive(
            canControl && !cyberneticOpen
        );

        cyberneticConrol.SetActive(
            canControl && cyberneticOpen
        );

        if (moveButton != null)
            moveButton.interactable =
                canControl && chapterScr.initiative > 0;

        if (attackButton != null)
            attackButton.interactable =
                canControl && chapterScr.initiative > 0;

        if (canControl && cyberneticOpen)
        {
            RefreshCyberneticButtons(
                selected.GetComponent<ChapterCyberneticScr>()
            );
        }
    }

    private bool IsPlayerChapter(ChapterMoveScr chapter)
    {
        if (playerTeam < 0 || playerTeam >= battleManager.teams.Count) return false;
        return battleManager.teams[playerTeam].chapter.Contains(chapter);
    }

    private void RefreshInfo(ChapterScr chapter)
    {
        textName.text = chapter.gameObject.name;

        // HP
        textHealth.text = chapter.health + "/" + (chapter.state.health + chapter.stateBonus.health);
        healthFill.fillAmount = (chapter.state.health + chapter.stateBonus.health) > 0 ? Mathf.Clamp01((float)chapter.health / (chapter.state.health + chapter.stateBonus.health)) : 0f;

        // очки дії: максимум 6 квадратів, зайві вимикаємо
        int maxActions = chapter.state.initiative + chapter.stateBonus.initiative;
        for (int i = 0; i < actionSquares.Length; i++)
        {
            bool active = i < maxActions;
            actionSquares[i].gameObject.SetActive(active);
            if (active)
                actionSquares[i].color = i < chapter.initiative ? actionFree : actionUsed;
        }

        // температура
        Cybernetics cybernetics = chapter.cybernetics;
        textHeating.text = cybernetics.heating + "/" + cybernetics.heatingMax;
        heatingFill.fillAmount = cybernetics.heatingMax > 0 ? Mathf.Clamp01((float)cybernetics.heating / cybernetics.heatingMax) : 0f;
    }

    // нагрів / ініціатива змінюються, поки панель відкрита
    private void RefreshCyberneticButtons(ChapterCyberneticScr cyber)
    {
        for (int i = 0; i < cyberneticButtons.Count; i++)
            cyberneticButtons[i].GetComponent<Button>().interactable = cyber != null && cyber.CanUse(cyberneticIndexes[i]);
    }

    // кнопка "Кібернетика" на панелі команд
    public void CyberneticControl()
    {
        ChapterMoveScr selected = battleManager.SelectedChapter;
        if (selected == null) return;

        battleManager.CommandCancel(); // скасовуємо Move / Attack, команду поставить кнопка кібернетики
        BuildCyberneticButtons(selected.GetComponent<ChapterScr>());
        cyberneticOpen = true;
    }

    // кнопка "Назад"
    public void CyberneticControlClose()
    {
        battleManager.CommandCancel();
        cyberneticOpen = false;
    }

    // по кнопці на кожну активну (не passive) кібернетику + розширення панелі
    private void BuildCyberneticButtons(ChapterScr chapter)
    {
        ChapterCyberneticScr cyber = chapter.GetComponent<ChapterCyberneticScr>();

        for (int i = 0; i < cyberneticButtons.Count; i++)
            Destroy(cyberneticButtons[i]);
        cyberneticButtons.Clear();
        cyberneticIndexes.Clear();

        List<CyberneticsData> items = chapter.cybernetics.cyberneticsitems;
        for (int i = 0; i < items.Count; i++)
        {
            CyberneticsData item = items[i];
            if (item == null || item.cyberneticsType == CyberneticsType.passive) continue;

            GameObject button = Instantiate(cyberneticButtonTemplate, cyberneticConrol.transform);
            button.SetActive(true);

            int index = i; // індекс в cyberneticsitems
            Button click = button.GetComponent<Button>();
            click.onClick = new Button.ButtonClickedEvent(); // прибираємо виклики шаблону з інспектора
            click.onClick.AddListener(() =>
            {
                Debug.Log("Cybernetic button clicked, index " + index);
                battleManager.CommandCybernetic(index);
            });
            click.interactable = cyber != null && cyber.CanUse(index);

            TMP_Text label = button.GetComponentInChildren<TMP_Text>();
            if (label != null) label.text = item.itemName;

            cyberneticButtons.Add(button);
            cyberneticIndexes.Add(index);
        }

        // 1 "Назад" + кнопки кібернетики
        RectTransform rect = cyberneticConrol.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(buttonWidth * (cyberneticButtons.Count + 1), rect.sizeDelta.y);
    }
}