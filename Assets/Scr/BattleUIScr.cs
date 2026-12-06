using UnityEngine;

public class BattleUIScr : MonoBehaviour
{
    public GameObject panelControl;
    public BattleManagerScr battleManager;
    private void Start()
    {
        panelControl.SetActive(false);
    }

    private void Update()
    {
        if (battleManager.teams[0].selectedChapterIndex == -1) 
        {
            print(battleManager.teams[0].selectedChapterIndex);
            panelControl.SetActive(false);
        }
            
        else
            panelControl.SetActive(true);
    }
}
