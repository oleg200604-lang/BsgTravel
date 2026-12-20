using UnityEngine;

public class BotScr : MonoBehaviour
{
    public BattleManagerScr battleManager;
    public ProgressManagerScr progressManager;

    public int[] botTeams = { 1 };
    public float delay = 1f;

    private float timer = 0f;

    private void Update()
    {
        if (battleManager.battleOver || !IsBotTurn())
        {
            timer = 0f;
            return;
        }

        if (battleManager.IsAnyChapterMoving())
            return;

        timer += Time.deltaTime;

        if (timer < delay) return;

        timer = 0f;

        MakeDecision();
    }

    public bool IsBotTurn()
    {
        return System.Array.IndexOf(
            botTeams,
            progressManager.CurrentTeamTurn
        ) >= 0;
    }

    private void MakeDecision()
    {
        progressManager.NextTurn();
    }
}