using UnityEngine;

public class BattleUIScr : MonoBehaviour
{
    public GameObject panelControl;
    public GameObject cyberneticConrol;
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

    public void CyberneticControl()
    {

        battleManager.currentCommand = Command.Abilities;
        panelControl.SetActive(false);
        cyberneticConrol.SetActive(true);
    }
    public void CyberneticControlClose()
    {
        panelControl.SetActive(true);
        cyberneticConrol.SetActive(false);
    }
}
