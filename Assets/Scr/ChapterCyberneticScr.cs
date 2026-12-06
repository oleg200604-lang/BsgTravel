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
    private List<Cybernetics> cybernetics;
    private void Start()
    {
        chaper = GetComponent<ChapterScr>();
        cybernetics = chaper.cybernetics;
    }
}

[System.Serializable]
public class Cybernetics
{
    public int heating, heatingMax;
    public int cooling, electricity;
    public List<CyberneticsItem> cyberneticsitems;
}
[CreateAssetMenu(fileName = "Cybernetics", menuName = "Item/Cybernetics")]
public class CyberneticsItem : ScriptableObject
{
    public string itemName;
    public int heating, heatingMax, cooling, electricity;
    public CyberneticsType cyberneticsType;
    public Weapon weapon;
    public Effect effect;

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

        EditorGUILayout.PropertyField(type);

        switch ((CyberneticsType)type.enumValueIndex)
        {
            case CyberneticsType.action:
                EditorGUILayout.PropertyField(effect, true);
                break;

            case CyberneticsType.attack:
                EditorGUILayout.PropertyField(weapon, true);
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