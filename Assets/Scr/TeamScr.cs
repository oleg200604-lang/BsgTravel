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
        selectedChapterIndex = -1;

        for (int i = 0; i < chapter.Count; i++)
        {
            if (chapter[i] == null) continue;

            ChapterScr chapterScr =
                chapter[i].GetComponent<ChapterScr>();

            chapterScr.NextTurn();
        }
    }
}