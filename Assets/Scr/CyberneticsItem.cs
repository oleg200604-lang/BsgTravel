using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

[CreateAssetMenu(fileName = "Cybernetics", menuName = "Item/Cybernetics")]
public class CyberneticsData : ScriptableObject
{
    public string itemName;
    public int heating, heatingMax, cooling, electricity;
    public CyberneticsType cyberneticsType;
    public WeaponData weapon;
    public Effect effect;
    public State cybernaticState;
    public TargetType targetType;
    public float range;


}


#if UNITY_EDITOR
[CustomEditor(typeof(CyberneticsData))]
public class CyberneticEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        SerializedProperty type = serializedObject.FindProperty("cyberneticsType");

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