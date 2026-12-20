using UnityEngine;
using UnityEngine.Tilemaps;
using System.Collections.Generic;
using Unity.VisualScripting;


[RequireComponent(typeof(ChapterScr))]
public class ChapterCyberneticScr : MonoBehaviour
{
    private ChapterScr chaper;
    private ChapterMoveScr moveScr;
    private ChapterAttackScr attackScr;
    private BattleManagerScr battle;
    private Tilemap tilemap;

    private bool aimingCybernetic = false;  // обрана кібернетика чекає клік по цілі (ally / enemy)
    private int selectedIndex = -1;
    private CyberneticsData activeItem;     // кібернетика, яка зараз стріляє через ChapterAttackScr

    public void Initialize(Tilemap tilemaps, BattleManagerScr manager)
    {
        tilemap = tilemaps;
        battle = manager;
        chaper = GetComponent<ChapterScr>();
        moveScr = GetComponent<ChapterMoveScr>();
        attackScr = GetComponent<ChapterAttackScr>();
        attackScr.OnFired += HandleAttackFired;
    }

    private void Start()
    {
        chaper = GetComponent<ChapterScr>();
        chaper.cybernetics.SystemCyberneyic();
    }

    // ================= Керування зі сторони менеджера =================

    // кнопка кібернетики обрана
    public void StartCybernetic(int index)
    {
        if (moveScr.IsMoving) return;
        if (index < 0 || index >= chaper.cybernetics.cyberneticsitems.Count) return;

        CyberneticsData cybernatic = chaper.cybernetics.cyberneticsitems[index];
        if (cybernatic == null || !HasHeating(cybernatic) || chaper.initiative <= 0)
        {
            battle.CommandCancel(); // перегрів, порожній слот або немає ініціативи
            return;
        }
        selectedIndex = index;

        switch (cybernatic.cyberneticsType)
        {
            case CyberneticsType.passive: // працює сама, команди не потребує
                battle.CommandCancel();
                break;

            case CyberneticsType.action:
                ActionCybernetic(chaper, index);
                battle.CommandCancel();
                break;

            case CyberneticsType.attack:
                activeItem = cybernatic;
                attackScr.StartAttack(cybernatic.weapon);
                break;

            case CyberneticsType.support:
                if (cybernatic.targetType == TargetType.self)
                {
                    ActionCybernetic(chaper, index);
                    battle.FinishAction();
                }
                else
                {
                    aimingCybernetic = true; // ally / enemy: чекаємо клік по цілі
                }
                break;
        }
    }

    public void CancelCybernetic()
    {
        aimingCybernetic = false;
        selectedIndex = -1;
        activeItem = null;
    }

    // клік по клітинці, поки обрана кібернетика
    public void HandleCyberneticFinished(Vector3Int target)
    {
        if (moveScr.IsMoving || selectedIndex < 0) return;
        target.z = 0;

        CyberneticsData cybernatic = chaper.cybernetics.cyberneticsitems[selectedIndex];

        // attack-кібернетика цілиться і стріляє через ChapterAttackScr
        if (cybernatic.cyberneticsType == CyberneticsType.attack)
        {
            attackScr.HandleAttackFinished(target);
            return;
        }

        if (!aimingCybernetic) return;

        ChapterMoveScr targetChapter = GetChapterAt(target);
        if (targetChapter == null) return;

        bool ally = GetTeam(targetChapter) == GetTeam(moveScr);
        if (cybernatic.targetType == TargetType.ally && !ally) return;
        if (cybernatic.targetType == TargetType.enemy && ally) return;

        Vector3 from = tilemap.GetCellCenterWorld(moveScr.CurrentCell);
        Vector3 to = tilemap.GetCellCenterWorld(target);
        if (Vector2.Distance(from, to) > cybernatic.range) return;

        ActionCybernetic(targetChapter.GetComponent<ChapterScr>(), selectedIndex);

        battle.FinishAction();
    }

    // постріл кібернетикою зроблено: нагрів
    private void HandleAttackFired()
    {
        if (activeItem == null) return;
        chaper.cybernetics.heating += activeItem.heating;
        activeItem = null;
    }

    // ================= Кастомізація =================

    // вставити кібернетику в персонажа; false - електромережа не дозволяє
    public bool InstallCybernetic(CyberneticsData cybernatic)
    {
        if (cybernatic == null || !chaper.cybernetics.CanInstallCyberneyic(cybernatic)) return false;
        chaper.cybernetics.InstallCyberneyic(cybernatic);
        chaper.ApplyEffect(); // оновити passive-бонуси
        return true;
    }

    // ================= Дії =================

    // chapters - ціль дії (для self - сам персонаж)
    public void ActionCybernetic(ChapterScr chapters, int index)
    {
        if (index >= 0 && index < chaper.cybernetics.cyberneticsitems.Count)
        {
            CyberneticsData cybernatic = chaper.cybernetics.cyberneticsitems[index];
            if (cybernatic == null) return;

            switch (cybernatic.cyberneticsType)
            {
                case CyberneticsType.passive:
                    // бонус рахується в ChapterScr.ApplyEffect (PassiveSystemCyberneyic),
                    // інакше ApplyEffect щоразу його обнуляє
                    break;

                case CyberneticsType.action:
                    ActionCybernetic(chaper, index);
                    battle.FinishAction();
                    break;

                case CyberneticsType.attack:
                    // стріляє через ChapterAttackScr, див. StartCybernetic
                    break;

                case CyberneticsType.support:
                    switch (cybernatic.targetType)
                    {
                        case TargetType.self:
                            UseEffect(chaper, cybernatic);
                            break;
                        case TargetType.ally:
                            UseEffect(chapters, cybernatic);
                            break;
                        case TargetType.enemy:
                            UseEffect(chapters, cybernatic);
                            break;
                        case TargetType.area:
                            break; // ще не реалізовано
                    }
                    break;

            }
        }
    }

    // чи можна використати кібернетику зараз (для UI)
    public bool CanUse(int index)
    {
        if (index < 0 || index >= chaper.cybernetics.cyberneticsitems.Count) return false;
        CyberneticsData cybernatic = chaper.cybernetics.cyberneticsitems[index];
        return cybernatic != null && HasHeating(cybernatic) && chaper.initiative > 0;
    }

    private bool HasHeating(CyberneticsData cybernatic)
    {
        return chaper.cybernetics.heating + cybernatic.heating <= chaper.cybernetics.heatingMax;
    }

    // ефект на ціль + нагрів власника
    private void UseEffect(ChapterScr target, CyberneticsData cybernatic)
    {
        if (!HasHeating(cybernatic) || chaper.initiative <= 0) return;
        target.AddEffect(cybernatic.effect.Clone());
        target.ApplyEffect();
        chaper.cybernetics.heating += cybernatic.heating;
        chaper.initiative--;
    }

    private ChapterMoveScr GetChapterAt(Vector3Int cell)
    {
        foreach (var team in battle.teams)
            foreach (var chapter in team.chapter)
                if (chapter.CurrentCell == cell) return chapter;
        return null;
    }

    private TeamScr GetTeam(ChapterMoveScr chapter)
    {
        foreach (var team in battle.teams)
            if (team.chapter.Contains(chapter)) return team;
        return null;
    }
}

[System.Serializable]
public class Cybernetics
{
    public int heating = 0, heatingMax = 3;
    public int cooling = 1, electricity = 5;
    public List<CyberneticsData> cyberneticsitems;
    public void SystemCyberneyic()
    {
        for (int i = 0; i < cyberneticsitems.Count; i++)
        {
            if (cyberneticsitems[i] == null) continue;
            heatingMax += cyberneticsitems[i].heatingMax;
            cooling += cyberneticsitems[i].cooling;
            electricity += cyberneticsitems[i].electricity;
        }

    }

    // електромережа після вставки не має піти нижче 0
    public bool CanInstallCyberneyic(CyberneticsData cybernatic)
    {
        return electricity + cybernatic.electricity >= 0;
    }

    public void InstallCyberneyic(CyberneticsData cybernatic)
    {
        cyberneticsitems.Add(cybernatic);
        heatingMax += cybernatic.heatingMax;
        cooling += cybernatic.cooling;
        electricity += cybernatic.electricity;
    }

    public void CoolingSystemCyberneyic()
    {
        heating -= cooling;
        if (heating < 0) heating = 0;
    }

    // passive-кібернетика додається в stateBonus (викликається з ChapterScr.ApplyEffect)
    public void PassiveSystemCyberneyic(State bonus)
    {
        for (int i = 0; i < cyberneticsitems.Count; i++)
        {
            if (cyberneticsitems[i] == null) continue;
            if (cyberneticsitems[i].cyberneticsType != CyberneticsType.passive) continue;
            bonus.speed += cyberneticsitems[i].cybernaticState.speed;
            bonus.precision += cyberneticsitems[i].cybernaticState.precision;
            bonus.health += cyberneticsitems[i].cybernaticState.health;
            bonus.initiative += cyberneticsitems[i].cybernaticState.initiative;
        }
    }

}
