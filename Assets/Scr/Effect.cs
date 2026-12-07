
using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif


public enum EffectTime
{
    onTurn, onMove, onAttack, onDeath, onHit, onDamage, onHeal
}
public enum EffectType
{
    none, accuracy, speed, evasion, stun, stunImmunity, reaction, boost, overload, crit, heal, provoked
}
[System.Serializable]
public class Effect
{
    public EffectTime effectTime;
    public EffectType effectType;
    public int effectTimer;
    public float effectPower;
}

#if UNITY_EDITOR

[CustomEditor(typeof(Effect))]
public class EffectEditor : Editor
{

}

#endif
