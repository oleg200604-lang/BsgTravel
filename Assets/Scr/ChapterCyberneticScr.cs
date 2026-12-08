using UnityEngine;
using System.Collections.Generic;
using Unity.VisualScripting;


#if UNITY_EDITOR
using UnityEditor;
#endif

[RequireComponent(typeof(ChapterScr))]
public class ChapterCyberneticScr : MonoBehaviour
{
    private ChapterScr chaper;
    private void Start()
    {
        chaper = GetComponent<ChapterScr>();
        chaper.cybernetics.SystemCyberneyic();
    }

    public void ActionCybernetic(ChapterScr chapters, int index)
    {
        if (index >= 0 && index < chapters.cybernetics.cyberneticsitems.Count)
        {
            CyberneticsItem cybernatic = chapters.cybernetics.cyberneticsitems[index];

            switch (cybernatic.cyberneticsType)
            {
                case CyberneticsType.passive:
                    chaper.stateBonus.speed += cybernatic.cybernaticState.speed;
                    chaper.stateBonus.precision += cybernatic.cybernaticState.precision;
                    break;

                case CyberneticsType.action:
                    if (chaper.cybernetics != null)
                    {
                        if (chaper.cybernetics.heating + cybernatic.heating <= chaper.cybernetics.heatingMax)
                        {
                            chaper.AddEffect(cybernatic.effect);
                        }
                    }
                    break;

                case CyberneticsType.attack:

                    break;

                case CyberneticsType.support:
                    switch (cybernatic.targetType)
                    {
                        case TargetType.self:
                            if (chaper.cybernetics != null)
                            {
                                if (chaper.cybernetics.heating + cybernatic.heating <= chaper.cybernetics.heatingMax)
                                {
                                    chaper.AddEffect(cybernatic.effect);
                                }
                            }
                            break;
                        case TargetType.ally:
                            break;
                    }
                    break;

            }
        }
    }



}

[System.Serializable]
public class Cybernetics
{
    public int heating, heatingMax;
    public int cooling, electricity;
    public List<CyberneticsItem> cyberneticsitems;
    public void SystemCyberneyic()
    {
        for (int i = 0; i < cyberneticsitems.Count; i++)
        {
            heatingMax += cyberneticsitems[i].heatingMax;
            cooling += cyberneticsitems[i].cooling;
            electricity += cyberneticsitems[i].electricity;
        }

    }

    public void CoolingSystemCyberneyic()
    {
        heating -= cooling;
        if (heating < 0) heating = 0;
    }
}
[CreateAssetMenu(fileName = "Cybernetics", menuName = "Item/Cybernetics")]
public class CyberneticsItem : ScriptableObject
{
    public string itemName;
    public int heating, heatingMax, cooling, electricity;
    public CyberneticsType cyberneticsType;
    public Weapon weapon;
    public Effect effect;
    public State cybernaticState;
    public TargetType targetType;
    public float range;
    

}


#if UNITY_EDITOR
[CustomEditor(typeof(CyberneticsItem))]
public class CyberneticEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        SerializedProperty type =  serializedObject.FindProperty("cyberneticsType");

        SerializedProperty effect = serializedObject.FindProperty("effect");

        SerializedProperty weapon = serializedObject.FindProperty("weapon");

        SerializedProperty heating = serializedObject.FindProperty("heating");

        SerializedProperty heatingMax = serializedObject.FindProperty("heatingMax");

        SerializedProperty cooling = serializedObject.FindProperty("cooling");

        SerializedProperty electricity = serializedObject.FindProperty("electricity");

        SerializedProperty cybernaticState = serializedObject.FindProperty("cybernaticState");

        SerializedProperty targetType = serializedObject.FindProperty("targetType");

        SerializedProperty range = serializedObject.FindProperty("range");

        EditorGUILayout.PropertyField(type);

        switch ((CyberneticsType)type.enumValueIndex)
        {
            case CyberneticsType.none:
                break;

            case CyberneticsType.passive:
                EditorGUILayout.PropertyField(heating);
                EditorGUILayout.PropertyField(heatingMax);
                EditorGUILayout.PropertyField(cooling);
                EditorGUILayout.PropertyField(electricity);
                EditorGUILayout.PropertyField(cybernaticState);
                break;

            case CyberneticsType.action:
                EditorGUILayout.PropertyField(heating);
                EditorGUILayout.PropertyField(heatingMax);
                EditorGUILayout.PropertyField(cooling);
                EditorGUILayout.PropertyField(electricity);
                EditorGUILayout.PropertyField(cybernaticState);

                EditorGUILayout.PropertyField(effect, true);
                break;

            case CyberneticsType.attack:
                EditorGUILayout.PropertyField(heating);
                EditorGUILayout.PropertyField(heatingMax);
                EditorGUILayout.PropertyField(cooling);
                EditorGUILayout.PropertyField(electricity);

                EditorGUILayout.PropertyField(weapon, true);
                break;

            case CyberneticsType.support:
                switch ((TargetType)targetType.enumValueIndex)
                {
                    case TargetType.self:
                        EditorGUILayout.PropertyField(heating);
                        EditorGUILayout.PropertyField(heatingMax);
                        EditorGUILayout.PropertyField(cooling);
                        EditorGUILayout.PropertyField(electricity);
                        EditorGUILayout.PropertyField(effect, true);
                        break;

                    case TargetType.ally:
                        EditorGUILayout.PropertyField(heating);
                        EditorGUILayout.PropertyField(heatingMax);
                        EditorGUILayout.PropertyField(cooling);
                        EditorGUILayout.PropertyField(electricity);
                        EditorGUILayout.PropertyField(effect, true);
                        EditorGUILayout.PropertyField(range);
                        break;

                    case TargetType.enemy:
                        EditorGUILayout.PropertyField(heating);
                        EditorGUILayout.PropertyField(heatingMax);
                        EditorGUILayout.PropertyField(cooling);
                        EditorGUILayout.PropertyField(electricity);
                        EditorGUILayout.PropertyField(effect, true);
                        EditorGUILayout.PropertyField(range);
                        break;

                    case TargetType.area:
                        EditorGUILayout.PropertyField(heating);
                        EditorGUILayout.PropertyField(heatingMax);
                        EditorGUILayout.PropertyField(cooling);
                        EditorGUILayout.PropertyField(electricity);
                        EditorGUILayout.PropertyField(effect, true);
                        EditorGUILayout.PropertyField(range);
                        break;
                }
                break;

        }
        serializedObject.ApplyModifiedProperties();
    }
}
#endif

public enum CyberneticsType
{
    none, passive, attack, support, action
}

public enum TargetType
{
    none, self, ally, enemy, area
}