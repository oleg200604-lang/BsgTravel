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

    }
}