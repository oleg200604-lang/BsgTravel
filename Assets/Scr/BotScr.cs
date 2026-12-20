using UnityEngine;

// ШІ. Керує командами з botTeams тими ж інструментами, що й гравець.
// Поки що робить одне: тисне "наступний хід".
public class BotScr : MonoBehaviour
{
    public BattleManagerScr battleManager;
    public ProgressManagerScr progressManager;
    public int[] botTeams = { 1 };
    public float delay = 1f; // пауза перед натисканням

    private float timer = 0f;

    private void Update()
    {
        if (battleManager.battleOver || System.Array.IndexOf(botTeams, battleManager.currentTeamTurn) < 0)
        {
            timer = 0f;
            return;
        }

        timer += Time.deltaTime;
        if (timer < delay) return;

        timer = 0f;
        progressManager.NextTurn();
    }
}