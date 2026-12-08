using System.Collections.Generic;
using UnityEngine;

public class TeamScr : MonoBehaviour
{
    public List<ChapterMoveScr> chapter;
    public int selectedChapterIndex = -1;

    public int[] enemy;
    public void SelectChapter(int index)
    {
        selectedChapterIndex = index;
    }

    public void NextTurn()
    {
        for (int i = 0; i < chapter.Count; i++)
        {
            ChapterScr chapterScr = chapter[i].GetComponent<ChapterScr>();
            chapterScr.cybernetics.CoolingSystemCyberneyic();
            chapterScr.TickEffects(EffectTime.onTurn);
            chapterScr.ApplyEffect();
        }
    }
}