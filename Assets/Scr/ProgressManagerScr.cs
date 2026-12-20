using System;
using UnityEngine;

public class ProgressManagerScr : MonoBehaviour
{
    public BattleManagerScr battleManager;

    [SerializeField] private int currentTeamTurn = 0;
    [SerializeField] private int currentRound = 1;

    public int CurrentTeamTurn => currentTeamTurn;
    public int CurrentRound => currentRound;

    public event Action<int> OnTurnChanged;

    public void NextTurn()
    {
        if (battleManager.battleOver) return;
        if (battleManager.teams.Count == 0) return;
        if (battleManager.IsAnyChapterMoving()) return;

        battleManager.DeselectCurrent();

        currentTeamTurn++;

        if (currentTeamTurn >= battleManager.teams.Count)
        {
            currentTeamTurn = 0;
            currentRound++;
        }

        battleManager.teams[currentTeamTurn].NextTurn();

        OnTurnChanged?.Invoke(currentTeamTurn);
    }
}