using UnityEngine;
using System.Collections.Generic;

public class ProgressManagerScr : MonoBehaviour
{
    public int currentTeamTurn = 0;
    public BattleManagerScr battleManager;
    public void NextTurn()
    {
        currentTeamTurn++;
        if (currentTeamTurn >= battleManager.teams.Count)
        {
            currentTeamTurn = 0;
            battleManager.currentTeamTurn = currentTeamTurn;
        }
        else
        {
            battleManager.currentTeamTurn = currentTeamTurn;
        }
        battleManager.teams[currentTeamTurn].NextTurn();
    }
}